using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The testing dialog: enter readings for each test of the unit's protocol (results and pass/fail are
/// worked out as you type), read the Testing Walkthrough, review the summary, save, and export a PDF
/// report. Opened read-only for completed sessions viewed by clients.
/// </summary>
public partial class TestSessionEditorViewModel : ViewModelBase
{
    public const int TestsTab = 0;
    public const int WalkthroughTab = 1;
    public const int SummaryTab = 2;
    public const int EquipmentTab = 3;
    public const int ImagesTab = 4;

    private readonly DialogManager _dialog;

    /// <summary>What was entered when the dialog opened or was last saved; compared to know whether closing would lose anything.</summary>
    private string? _savedState;

    /// <summary>What to do once the dialog has closed, while the question about unsaved changes is showing.</summary>
    private Action? _afterClose;
    private readonly TestSession? _existing;

    /// <summary>The stored session's id: the existing one, or the draft saved after an error.</summary>
    private int? _sessionId;

    /// <summary>Stored results for tests no longer in the protocol: kept unchanged when saving.</summary>
    private readonly List<TestResult> _archived = new();

    /// <param name="retestOf">
    /// A completed test with failures: the new test holds only its failed items and is linked back to it, so its
    /// follow-up issues show the retest.
    /// </param>
    public TestSessionEditorViewModel(DialogManager dialog, Sites site, Units unit, TestProtocol protocol,
        TestSession? existing = null, bool readOnly = false, TestSession? retestOf = null)
    {
        _dialog = dialog;
        _existing = existing;
        _stamp = existing;
        Site = site;
        Unit = unit;
        Protocol = protocol;
        IsReadOnly = readOnly || GlobalConfig.currentUser is { } user && !ClientAccess.CanEdit(user);
        _retestOfSessionId = existing?.RetestOfSessionId ?? retestOf?.Id;

        _testDateText = (existing?.TestDate ?? DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _testType = existing?.TestType ?? (retestOf is null ? TestSession.TestTypes[0] : "Post-repair");
        _physicist = existing?.Physicist ?? GlobalConfig.currentUser?.DisplayName;
        _sessionNotes = existing?.Notes;

        // A retest shows only the items that failed (or, reopened, the items it holds).
        HashSet<string>? only = null;
        if (retestOf is not null)
            only = retestOf.Results.Where(r => r.Status == TestStatus.Fail).Select(r => r.TestId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        else if (existing?.RetestOfSessionId is not null)
            only = existing.Results.Select(r => r.TestId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        _previous = LoadPrevious(unit, existing);
        var previousResults = _previous?.Results.ToDictionary(r => r.TestId, StringComparer.OrdinalIgnoreCase)
                              ?? new Dictionary<string, TestResult>(StringComparer.OrdinalIgnoreCase);

        var stored = existing?.Results.ToDictionary(r => r.TestId, StringComparer.OrdinalIgnoreCase)
                     ?? new Dictionary<string, TestResult>(StringComparer.OrdinalIgnoreCase);
        string? previousSection = null;
        var number = 0;
        foreach (var definition in protocol.Tests)
        {
            if (only is not null && !only.Contains(definition.Id)) continue;
            stored.Remove(definition.Id, out var result);
            previousResults.TryGetValue(definition.Id, out var previous);
            var entry = new TestEntryViewModel(this, definition, number++, result,
                isFirstInSection: !string.Equals(previousSection, definition.Section, StringComparison.OrdinalIgnoreCase),
                previous: previous);
            previousSection = definition.Section;
            Tests.Add(entry);
            Walkthrough.Add(new WalkthroughEntryViewModel(this, entry, unit));
        }

        _archived.AddRange(stored.Values);
        _sessionId = existing?.Id;
        LoadInstruments(existing);
        UpdateSummary();
        InitImages();
        InitWalkthroughImages();

        // If Olympus hits an unexpected error while this dialog is open, the readings are saved as a draft.
        _savedState = CurrentState();
        if (!IsReadOnly) CrashHandler.RegisterDraftSaver(this, SaveDraftAfterError);
    }

    /// <summary>
    /// Opens a test session on its resolved suite: results come from the formula engine, a changed reading re-evaluates
    /// the test and its dependants in order. The session is a new one from <see cref="TestSessionFactory"/> (no id) or a
    /// stored, stamped one; a test session from before suites (no stamp) keeps using the <see cref="TestProtocol"/> constructor.
    /// </summary>
    /// <param name="dialog">The dialog manager that shows this testing dialog.</param>
    /// <param name="site">The site of the unit.</param>
    /// <param name="unit">The unit under test.</param>
    /// <param name="resolved">The resolved suite of the session's suite version and override layers.</param>
    /// <param name="session">The test session to enter or view.</param>
    /// <param name="readOnly">True to view it without editing.</param>
    /// <param name="mode">
    /// <see cref="SessionMode.Trial"/> for a trial run of a draft suite version: nothing is ever saved (no session, results,
    /// draft, report, audit entry or image link) and closing discards everything.
    /// </param>
    public TestSessionEditorViewModel(DialogManager dialog, Sites site, Units unit, ResolvedSuite resolved, TestSession session,
        bool readOnly = false, SessionMode mode = SessionMode.Normal)
    {
        Mode = mode;
        _dialog = dialog;
        _existing = session.Id is null ? null : session;
        _stamp = session;
        _suite = resolved;
        _unitAttributes = UnitAttributeReader.FromSnapshot(session.UnitAttributes, session.UnitType);
        Site = site;
        Unit = unit;
        Protocol = ProtocolOf(resolved, session);
        IsReadOnly = readOnly || GlobalConfig.currentUser is { } user && !ClientAccess.CanEdit(user);
        _retestOfSessionId = session.RetestOfSessionId;

        _testDateText = session.TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _testType = _existing is null && IsRetest ? "Post-repair" : session.TestType;
        _physicist = session.Physicist ?? GlobalConfig.currentUser?.DisplayName;
        _sessionNotes = session.Notes;
        StartNotice = session.StartNotice;
        SuiteNotices = string.Join("\n", resolved.Notices.Where(n => !string.IsNullOrWhiteSpace(n) &&
                                                                   session.StartNotice?.Contains(n, StringComparison.Ordinal) != true));

        var tests = resolved.TestList;
        _graph = SuiteDependencyGraph.Build(tests);
        _previous = LoadPrevious(unit, session);
        var previousResults = _previous?.Results.ToDictionary(r => r.TestId, StringComparer.OrdinalIgnoreCase)
                              ?? new Dictionary<string, TestResult>(StringComparer.OrdinalIgnoreCase);
        var stored = session.Results.ToDictionary(r => r.TestId, StringComparer.OrdinalIgnoreCase);
        var carried = CarriedFor(session, resolved, out var carriedFrom);
        _carried = carried;
        _carriedFrom = carriedFrom;

        var statuses = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in session.Results.Concat(carried)) statuses.TryAdd(row.TestId, row.Status);
        bool IsNotPerformed(string id) => statuses.TryGetValue(id, out var status) && status == TestStatus.NotPerformed;

        // A retest holds only some of the suite's tests; any other session holds them all.
        var only = IsRetest ? stored.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
        string? previousSection = null;
        var number = 0;
        _loadingSuite = true;
        foreach (var test in tests)
        {
            if (only is not null && !only.Contains(test.Id)) continue;
            var definition = Protocol.Find(test.Id)!;
            stored.Remove(test.Id, out var result);
            var previous = EarlierResult(previousResults, resolved.IdsOf(test.Id));
            if (previous is not null && !Comparable(previous, test)) previous = null;

            // A stored Not performed row whose test reads a Not performed test was propagated, not marked: it must clear when that test gets a result.
            // A test that reads a test left out by a condition was propagated too (E311); left-out ids are not in the graph.
            var marked = result?.Inputs.GetValueOrDefault(":markedNotPerformed") == "true" ||
                IsNotPerformed(test.Id) && !_graph.DependsOn(test.Id).Any(IsNotPerformed) && !ReadsLeftOut(test, resolved.LeftOutIds);
            var entry = new TestEntryViewModel(this, definition, number++, result,
                isFirstInSection: !string.Equals(previousSection, definition.Section, StringComparison.OrdinalIgnoreCase),
                previous: previous, suiteTest: test, notPerformed: marked);
            previousSection = definition.Section;
            Tests.Add(entry);
            _suiteEntries[test.Id] = entry;
            Walkthrough.Add(new WalkthroughEntryViewModel(this, entry, unit));
        }

        _loadingSuite = false;
        ApplyForEachHeaders();
        foreach (var row in carried)
            if (resolved.Find(row.TestId) is { } found)
            {
                _suiteResults[found.Test.Id] = new SuiteTestResult(found.Test.Id, row.TestName,
                    new TestEvaluation(row.ResultValue, row.Status ?? TestStatus.Incomplete, string.Empty), row.ResultValue, null, row.LimitMin, row.LimitMax, null);
                CarriedResults.Add(new CarriedResultViewModel(row, row.CarriedFromDate ?? carriedFrom));
            }

        InitPages(session);
        foreach (var id in _graph.Order.Concat(_graph.Unordered)) EvaluateSuiteEntry(id);
        UpdatePageDisplay();

        _archived.AddRange(stored.Values);
        // A trial run has no stored session: with no id, nothing can be linked to it or saved over it.
        _sessionId = IsTrial ? null : session.Id;
        LoadInstruments(_existing);
        UpdateSummary();
        InitImages();
        InitWalkthroughImages();

        _savedState = CurrentState();
        // A trial run never saves a draft after an error, so it does not register.
        if (!IsReadOnly && !IsTrial) CrashHandler.RegisterDraftSaver(this, SaveDraftAfterError);
    }

    // ------------------------------------------------------------------ the resolved suite

    /// <summary>The session whose suite assignment stamp is kept when saving (null for a new test on a protocol).</summary>
    private readonly TestSession? _stamp;

    /// <summary>The resolved suite this dialog evaluates against; null on the protocol path.</summary>
    private readonly ResolvedSuite? _suite;

    /// <summary>The resolved suite's constants (empty on the protocol path), for the symbols of the walkthrough's typeset formulas.</summary>
    internal IReadOnlyList<SuiteConstant> SuiteConstants => _suite?.Constants ?? Array.Empty<SuiteConstant>();

    /// <summary>The unit attribute snapshot of the test session, read by formulas through <c>{unit.key}</c>.</summary>
    private readonly IReadOnlyDictionary<string, UnitAttributeValue>? _unitAttributes;

    private readonly SuiteDependencyGraph? _graph;
    private readonly bool _loadingSuite;
    private readonly List<TestResult> _carried = new();
    private readonly DateTime? _carriedFrom;
    private readonly Dictionary<string, TestEntryViewModel> _suiteEntries = new(StringComparer.Ordinal);

    /// <summary>The latest result of each test by id, including the carried results of a retest: what formulas read.</summary>
    private readonly Dictionary<string, SuiteTestResult> _suiteResults = new(StringComparer.Ordinal);

    /// <summary>What Start from last changed (the suite version differs from the last test), or null.</summary>
    public string? StartNotice { get; }

    public bool HasStartNotice => !string.IsNullOrWhiteSpace(StartNotice);

    /// <summary>The resolved suite's notices (for example a test kept because the unit has no value for a condition field) that the start notice does not already say; empty when there are none.</summary>
    public string SuiteNotices { get; private set; } = string.Empty;

    public bool HasSuiteNotices => !string.IsNullOrWhiteSpace(SuiteNotices);

    /// <summary>The earlier result of a test: the first of its ids (its id, then its previous ids) that the earlier test session has.</summary>
    private static TestResult? EarlierResult(IReadOnlyDictionary<string, TestResult> earlier, IEnumerable<string> ids)
    {
        foreach (var id in ids)
            if (earlier.TryGetValue(id, out var result)) return result;
        return null;
    }

    /// <summary>The stored results of the original test that a retest's tests read: read-only.</summary>
    public ObservableCollection<CarriedResultViewModel> CarriedResults { get; } = new();

    public bool HasCarriedResults => CarriedResults.Count > 0;

    /// <summary>Re-evaluates a test whose reading changed, then its transitive dependants in order, then the summary.</summary>
    internal void ReevaluateFrom(TestEntryViewModel changed)
    {
        if (_graph is null || _loadingSuite || changed.SuiteTest is null) return;
        foreach (var id in _graph.AffectedBy(changed.SuiteTest.Id)) EvaluateSuiteEntry(id);
        UpdatePageDisplay();
        UpdateSummary();
    }

    private void EvaluateSuiteEntry(string id)
    {
        if (_suite is null || !_suiteEntries.TryGetValue(id, out var entry) || entry.SuiteTest is null) return;
        var conflicted = _pageRevisions.Any(p => p.Value.Conflict && _pageReaders[p.Key].Contains(id));
        var result = conflicted ? new SuiteTestResult(id, entry.Name,
            new TestEvaluation(null, TestStatus.Incomplete, "Resolve the page conflict"), null, null, null, null, null) :
            SuiteTestEvaluator.Evaluate(entry.SuiteTest, entry.Values(), _suite.Constants, _suiteResults, entry.NotPerformed,
                _unitAttributes, _suite.LeftOutIds, _pageSlots, evaluatePages: false);
        _suiteResults[id] = result;
        entry.ApplySuiteResult(result);
    }

    /// <summary>True when a formula, limit or condition of the test reads the result of a test that a condition left out of this unit's suite.</summary>
    private static bool ReadsLeftOut(SuiteTest test, IReadOnlyList<string> leftOutIds)
    {
        if (leftOutIds.Count == 0 || test.IsChecklist) return false;
        foreach (var text in new[] { test.Formula, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass, test.When })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            var parsed = FormulaParser.Parse(text);
            if (parsed.Root is not null && FormulaWalker.TestIds(parsed.Root).Any(id => leftOutIds.Contains(id, StringComparer.Ordinal))) return true;
        }

        return false;
    }

    /// <summary>True when an earlier result can be compared with this suite test: same kind and the same unit of the result.</summary>
    private static bool Comparable(TestResult earlier, SuiteTest test) =>
        TestMethods.Is(earlier.Method, TestMethods.Checklist) == test.IsChecklist &&
        string.Equals(string.IsNullOrWhiteSpace(earlier.ResultUnit) ? null : earlier.ResultUnit.Trim(),
            string.IsNullOrWhiteSpace(test.ResultUnit) ? null : test.ResultUnit.Trim(), StringComparison.Ordinal);

    /// <summary>
    /// The carried results of a retest: those on the session when it was just created, or (they are not stored) read
    /// again along the chain of retests when a draft retest is reopened.
    /// </summary>
    private static List<TestResult> CarriedFor(TestSession session, ResolvedSuite resolved, out DateTime? fromDate)
    {
        fromDate = session.CarriedFromDate;
        if (session.CarriedResults.Count > 0 || session.Id is null || session.RetestOfSessionId is null)
            return session.CarriedResults;

        try
        {
            var carried = TestSessionFactory.CarriedForStoredRetest(session, resolved);
            fromDate = carried.FirstOrDefault()?.CarriedFromDate ?? fromDate;
            return carried;
        }
        catch (SqliteException e)
        {
            Console.WriteLine($"[Olympus] Could not read the original test: {e.Message}");
            return new List<TestResult>();
        }
    }

    /// <summary>The resolved suite in the shape the dialog, walkthrough and report show; results come from the formula engine, not from this.</summary>
    private static TestProtocol ProtocolOf(ResolvedSuite resolved, TestSession session) => new()
    {
        Name = session.ProtocolName ?? string.Empty,
        Version = session.ProtocolVersion,
        UnitType = session.UnitType,
        Equipment = resolved.Equipment.ToList(),
        GeneralNotes = resolved.GeneralNotes.ToList(),
        Tests = resolved.TestList.Select(t => new TestDefinition
        {
            Id = t.Id,
            Name = t.Name,
            Section = t.Section,
            Reference = t.Reference,
            Method = t.IsChecklist ? TestMethods.Checklist : t.IsInformational ? InformationalMethod : "formula",
            ResultUnit = t.ResultUnit,
            Decimals = t.Decimals,
            Inputs = t.Inputs.Select(i => new TestInput { Id = i.Id, Label = i.Label, Unit = i.Unit, Nominal = i.Nominal }).ToList(),
            Limits = LiteralLimits(t.Limits),
            Criteria = t.Criteria,
            Walkthrough = t.Walkthrough
        }).ToList()
    };

    /// <summary>The <c>TestResults.Method</c> stored for an Informational test.</summary>
    public const string InformationalMethod = "informational";

    /// <summary>Limits that are plain numbers, so they can be shown before the test has a result. Formula limits appear once evaluated.</summary>
    private static TestLimits? LiteralLimits(SuiteLimits? limits)
    {
        static double? Literal(string? text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

        var min = Literal(limits?.Min);
        var max = Literal(limits?.Max);
        return min is null && max is null ? null : new TestLimits { Min = min, Max = max };
    }

    public Sites Site { get; }
    public Units Unit { get; }
    public TestProtocol Protocol { get; }
    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;
    public bool IsNew => _existing is null;

    /// <summary>How this dialog runs: a normal test session, or a trial run of a draft suite version where nothing is saved.</summary>
    public SessionMode Mode { get; }

    /// <summary>True in a trial run (spec §8.4): Save Draft, Complete and Export PDF are hidden and nothing is ever written.</summary>
    public bool IsTrial => Mode == SessionMode.Trial;

    /// <summary>True when Export PDF may be shown at all: never in a trial run.</summary>
    public bool ShowSessionActions => !IsTrial;

    /// <summary>True when the Save Draft button is shown.</summary>
    public bool ShowSaveDraft => ShowSessionActions && CanSaveDraft;

    /// <summary>True when the Complete (or Save Amendment) button is shown.</summary>
    public bool ShowComplete => ShowSessionActions && CanEdit;

    /// <summary>True when image series can be linked to or unlinked from a test: editable, and not a trial run (nothing is saved there, so there is nothing to link to).</summary>
    public bool CanLinkImages => CanEdit && !IsTrial;

    public string Title => IsTrial ? "Trial run: nothing is saved"
        : IsReadOnly ? "Test Results"
        : IsRetest ? (IsNew ? "Retest of Failed Items" : "Edit Retest")
        : IsSigned ? "Amend Signed Test"
        : IsNew ? "New Test" : "Edit Test";

    // ------------------------------------------------------------------ signing, amendments and retests

    private readonly int? _retestOfSessionId;

    /// <summary>True when this test re-measures only the failed items of an earlier one.</summary>
    public bool IsRetest => _retestOfSessionId is not null;

    public string RetestText => _suite is null
        ? "Retest: only the items that failed are listed. Completing it links the result to the original test's follow-ups."
        : "Retest: the items that failed and the tests that use their results are listed. Completing it links the result to the original test's follow-ups.";

    /// <summary>True when the stored test has been signed: changes are saved as an amendment with a reason.</summary>
    public bool IsSigned => _existing?.IsSigned == true;

    public bool CanSaveDraft => CanEdit && !IsSigned;
    public bool NeedsAmendmentReason => CanEdit && IsSigned;
    public string CompleteText => IsSigned ? "Save Amendment" : "Complete";

    public string SignedText => _existing is { IsSigned: true } s
        ? $"Signed by {s.SignedBy}, {s.SignedCredentials} on {s.SignedDate!.Value.ToLocalTime():d} · version {s.Version}"
        : string.Empty;

    /// <summary>Why a signed test is being changed (required to save; recorded in the audit trail).</summary>
    [ObservableProperty] private string? _amendmentReason;

    // ------------------------------------------------------------------ the previous test

    private readonly TestSession? _previous;

    private static TestSession? LoadPrevious(Units unit, TestSession? existing)
    {
        if (unit.id is not { } unitId) return null;
        try
        {
            return TestManager.GetPreviousCompleted(unitId, existing?.Id, existing?.TestDate ?? DateTime.Today);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not read the previous test: {e.Message}");
            return null;
        }
    }

    public bool HasPrevious => _previous is not null;
    public string PreviousText => _previous is { } p ? $"Previous test: {p.TestType}, {p.TestDateDisplay}" : string.Empty;

    /// <summary>Copying is offered while nothing is locked; readings already typed are never overwritten.</summary>
    public bool CanFillFromPrevious => CanEdit && !IsSigned && HasPrevious;

    /// <summary>
    /// Copies the previous test's readings into every empty field, and ticks the instruments it used that are still
    /// in calibration. Each copied value is still checked against the limits, and changed fields are easy to spot
    /// because the Previous value is shown beside each test.
    /// </summary>
    [RelayCommand]
    private void FillFromPrevious()
    {
        if (!CanFillFromPrevious || _previous is null) return;
        var filled = 0;
        var byId = _previous.Results.ToDictionary(r => r.TestId, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Tests)
        {
            // The earlier result is found under the test's id or one of its previous ids; readings copy by index.
            if (EarlierResult(byId, _suite?.IdsOf(entry.Definition.Id) ?? new[] { entry.Definition.Id }) is not { } last) continue;
            if (entry.SuiteTest is not null && TestMethods.Is(last.Method, TestMethods.Checklist) != entry.IsChecklist) continue;
            filled += entry.FillFrom(last);
        }

        var used = _previous.Instruments.Select(i => i.InstrumentId).ToHashSet();
        foreach (var instrument in Instruments.Where(i => !i.IsSelected && !i.IsExpired && used.Contains(i.InstrumentId)))
            instrument.IsSelected = true;

        var pageCopy = FillPreviousPages(_previous);
        filled += pageCopy.Count;
        InfoMessage = filled == 0
            ? "Every field already has a value: nothing was copied."
            : $"Copied {filled} reading{(filled == 1 ? "" : "s")} from the {_previous.TestDateDisplay} test. Check each one before completing.";
        if (pageCopy.Notice.Length > 0) InfoMessage += "\n" + pageCopy.Notice;
    }

    /// <summary>A neutral message (not an error): what an import or copy did.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasInfoMessage))]
    private string? _infoMessage;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage);

    // ------------------------------------------------------------------ meter files

    /// <summary>Reads a CSV exported by the dosimeter's software and fills the matching readings.</summary>
    [RelayCommand]
    private async Task ImportMeterFile(Control? anchor)
    {
        if (!CanEdit || TopLevel.GetTopLevel(anchor) is not { } top) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Import meter readings (CSV)",
            AllowMultiple = false,
            FileTypeFilter = new[] { ExportService.CsvFile }
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new System.IO.StreamReader(stream);
            var text = await reader.ReadToEndAsync();
            var parsed = MeterImport.Parse(text);
            var (filled, unmatched) = ApplyReadings(parsed.Readings);
            var notes = parsed.Warnings.Concat(unmatched.Count == 0 ? Array.Empty<string>() : new[] { "Not matched: " + string.Join(", ", unmatched) });
            InfoMessage = $"Filled {filled} reading{(filled == 1 ? "" : "s")} from {files[0].Name}." +
                          (notes.Any() ? " " + string.Join(" ", notes) : "");
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            ValidationMessage = $"Could not read the file: {e.Message}";
        }
    }

    /// <summary>
    /// Puts meter readings into the matching fields: a reading whose name matches a field's label fills that field;
    /// otherwise one that matches a test's name fills the test when it has a single reading. Returns how many fields
    /// were filled and the names that matched nothing.
    /// </summary>
    public (int Filled, IReadOnlyList<string> Unmatched) ApplyReadings(IEnumerable<MeterReading> readings)
    {
        var filled = 0;
        var unmatched = new List<string>();
        foreach (var reading in readings)
        {
            if (reading.Value is not { } value)
            {
                unmatched.Add(reading.Name);
                continue;
            }

            var input = Tests.SelectMany(t => t.Inputs).FirstOrDefault(i => i.IsNumeric &&
                            string.Equals(i.Label, reading.Name, StringComparison.OrdinalIgnoreCase))
                        ?? Tests.Where(t => string.Equals(t.Name, reading.Name, StringComparison.OrdinalIgnoreCase))
                            .Select(t => t.Inputs.Count(i => i.IsNumeric) == 1 ? t.Inputs.First(i => i.IsNumeric) : null)
                            .FirstOrDefault(i => i is not null);
            if (input is null)
            {
                unmatched.Add(reading.Name);
                continue;
            }

            // The first empty reading of the input. A multi-reading input with none empty is reported as unmatched and left as it is.
            var target = input.FirstEmptyReading() ?? (input.Readings.Count == 1 ? input.Readings[0] : null);
            if (target is null)
            {
                unmatched.Add(reading.Name);
                continue;
            }

            target.Value = value.ToString(CultureInfo.CurrentCulture);
            filled++;
        }

        return (filled, unmatched);
    }

    // ------------------------------------------------------------------ keyboard entry

    /// <summary>Every reading box in the order they are shown, skipping tests marked Not performed.</summary>
    private List<ReadingViewModel> ActiveReadings() =>
        Tests.Where(t => t.Status != TestStatus.NotPerformed).SelectMany(t => t.Inputs).SelectMany(i => i.Readings).ToList();

    /// <summary>
    /// The reading box after this one, in the order they are shown: the next reading of the same input, then the first
    /// reading of the next input, skipping tests marked Not performed. Null after the last one. Enter in a reading moves here.
    /// </summary>
    public ReadingViewModel? NextReading(ReadingViewModel current)
    {
        var all = ActiveReadings();
        var index = all.IndexOf(current);
        return index >= 0 && index + 1 < all.Count ? all[index + 1] : null;
    }

    /// <summary>
    /// The input after this one, in the order they are shown, skipping tests marked Not performed. Null after the
    /// last input.
    /// </summary>
    public TestInputViewModel? NextInput(TestInputViewModel current)
    {
        var all = Tests.Where(t => t.Status != TestStatus.NotPerformed).SelectMany(t => t.Inputs).ToList();
        var index = all.IndexOf(current);
        return index >= 0 && index + 1 < all.Count ? all[index + 1] : null;
    }

    /// <summary>The first reading still to enter (where the cursor starts), or null when every input has its readings.</summary>
    public ReadingViewModel? FirstEmptyReading() =>
        Tests.Where(t => t.Status != TestStatus.NotPerformed).SelectMany(t => t.Inputs).Where(i => i.NeedsReading)
            .Select(i => i.FirstEmptyReading()).FirstOrDefault(r => r is not null);

    /// <summary>The first input that still needs a reading, or null when every reading has a value.</summary>
    public TestInputViewModel? FirstEmptyInput() =>
        Tests.Where(t => t.Status != TestStatus.NotPerformed).SelectMany(t => t.Inputs).FirstOrDefault(i => i.NeedsReading);

    public string Subtitle =>
        $"{Site.Name} · {Unit.Modality} · {ExportService.UnitLabel(Unit)}" +
        (string.IsNullOrWhiteSpace(Unit.SerialNumber) ? "" : $" · S/N {Unit.SerialNumber}") +
        (string.IsNullOrWhiteSpace(Unit.Room) ? "" : $" · Room {Unit.Room}");

    public string ProtocolText => $"{Protocol.Name} · version {Protocol.Version}" +
                                  (_existing is { } s && s.ProtocolVersion != Protocol.Version
                                      ? $" (this session was tested with version {s.ProtocolVersion})"
                                      : "");

    /// <summary>A problem reading the protocol file (the built-in default is used instead).</summary>
    public string? ProtocolProblem { get; init; }

    public bool HasProtocolProblem => !string.IsNullOrWhiteSpace(ProtocolProblem);

    public string? ProtocolFile => Protocol.SourceFile;

    [ObservableProperty] private int _selectedTabIndex = TestsTab;

    /// <summary>The test date as typed (yyyy-mm-dd, or any date the current culture understands).</summary>
    [ObservableProperty] private string? _testDateText;

    /// <summary>The test date: what the date field shows and sets. It reads and writes <see cref="TestDateText" />.</summary>
    public DateTime? TestDate
    {
        get => DateTime.TryParseExact(TestDateText?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ||
               DateTime.TryParse(TestDateText?.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.None, out d)
            ? d.Date
            : null;
        set => TestDateText = value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
    [ObservableProperty] private string _testType;
    [ObservableProperty] private string? _physicist;
    [ObservableProperty] private string? _sessionNotes;

    public IReadOnlyList<string> TestTypes => TestSession.TestTypes;

    /// <summary>Every test in protocol order (section headers are shown on the first test of each section).</summary>
    public ObservableCollection<TestEntryViewModel> Tests { get; } = new();

    /// <summary>The walkthrough for each test, in the same order.</summary>
    public ObservableCollection<WalkthroughEntryViewModel> Walkthrough { get; } = new();

    // ------------------------------------------------------------------ test equipment

    /// <summary>Active instruments to choose from, plus any this session recorded (as they were then).</summary>
    public ObservableCollection<InstrumentChoiceViewModel> Instruments { get; } = new();

    public bool HasInstruments => Instruments.Count > 0;
    public string InstrumentsSummary => Instruments.Count(i => i.IsSelected) switch
    {
        0 => "No test equipment recorded for this test",
        1 => "1 instrument used",
        var n => $"{n} instruments used"
    };

    private void LoadInstruments(TestSession? existing)
    {
        var used = existing?.Instruments ?? new List<SessionInstrument>();
        List<TestInstrument> active;
        try
        {
            active = InstrumentManager.GetInstruments();
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load the test equipment: {e.Message}");
            active = new List<TestInstrument>();
        }

        var day = TestDate ?? DateTime.Today;
        // A completed test keeps the calibration it was tested with; a draft picks up a recalibration made since.
        var keepRecorded = existing?.IsComplete == true;
        foreach (var instrument in active)
        {
            var record = used.FirstOrDefault(u => u.InstrumentId == instrument.Id);
            if (IsReadOnly && record is null) continue;   // viewing: only what was used
            Instruments.Add(new InstrumentChoiceViewModel(this, instrument, record, day, keepRecorded));
        }

        // Instruments used then but since retired or deleted: shown as recorded.
        foreach (var record in used.Where(u => active.All(a => a.Id != u.InstrumentId)))
            Instruments.Add(new InstrumentChoiceViewModel(this, null, record, day, keepRecorded: true));
    }

    partial void OnTestDateTextChanged(string? value)
    {
        OnPropertyChanged(nameof(TestDate));
        var day = TestDate ?? DateTime.Today;
        foreach (var instrument in Instruments) instrument.Evaluate(day);
    }

    internal void InstrumentsChanged() => OnPropertyChanged(nameof(InstrumentsSummary));

    public string? ProtocolDescription => Protocol.Description;
    public IReadOnlyList<string> Equipment => Protocol.Equipment;
    public IReadOnlyList<string> GeneralNotes => Protocol.GeneralNotes;
    public bool HasEquipment => Protocol.Equipment.Count > 0;
    public bool HasGeneralNotes => Protocol.GeneralNotes.Count > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // ------------------------------------------------------------------ summary

    [ObservableProperty] private int _passCount;
    [ObservableProperty] private int _failCount;
    [ObservableProperty] private int _incompleteCount;
    [ObservableProperty] private int _notPerformedCount;

    /// <summary>How many tests have a value and no pass/fail judgement (Informational tests): not counted as passed or failed.</summary>
    [ObservableProperty] private int _recordedCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(OverallIsPass), nameof(OverallIsFail), nameof(OverallIsIncomplete))]
    private string _overallResult = TestStatus.Incomplete;

    public bool OverallIsPass => OverallResult == TestStatus.Pass;
    public bool OverallIsFail => OverallResult == TestStatus.Fail;
    public bool OverallIsIncomplete => !OverallIsPass && !OverallIsFail;

    public string ProgressText => $"{DoneCount} of {TotalCount} tests done";

    /// <summary>Tests with a result or marked Not performed: the footer's progress bar value (of <see cref="TotalCount" />).</summary>
    public int DoneCount => Tests.Count - IncompleteCount;

    public int TotalCount => Tests.Count;

    internal void UpdateSummary()
    {
        PassCount = Tests.Count(t => t.Status == TestStatus.Pass);
        FailCount = Tests.Count(t => t.Status == TestStatus.Fail);
        IncompleteCount = Tests.Count(t => t.Status == TestStatus.Incomplete);
        NotPerformedCount = Tests.Count(t => t.Status == TestStatus.NotPerformed);
        RecordedCount = Tests.Count(t => t.Status == TestStatus.Recorded);
        OverallResult = TestStatus.Overall(Tests.Select(t => t.Status));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(DoneCount));
        OnPropertyChanged(nameof(TotalCount));
        RefreshGroups();
    }

    // ------------------------------------------------------------------ walkthrough step images

    /// <summary>The Assets subfolder that holds step images.</summary>
    internal const string StepImageFolder = "TestSuites/images";

    private bool _walkthroughImagesRequested;

    /// <summary>
    /// Where the walkthrough's step images are read from. Tests point it at a store in a throw-away folder; it is read each time
    /// pictures are loaded.
    /// </summary>
    internal ContentImageStore StepImageStore { get; set; } = new(StepImageFolder);

    /// <summary>The load that the first showing of the Testing Walkthrough tab started (completed when none has started).</summary>
    internal Task WalkthroughImagesLoad { get; private set; } = Task.CompletedTask;

    private void InitWalkthroughImages() => InnerDialog.Register<Olympus_2.Views.DocumentViewerView, DocumentViewerViewModel>();

    /// <summary>The first time the Testing Walkthrough tab is shown, its step images are loaded (later showings reuse them).</summary>
    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value != WalkthroughTab || _walkthroughImagesRequested) return;
        _walkthroughImagesRequested = true;
        WalkthroughImagesLoad = LoadWalkthroughImagesAsync();
    }

    /// <summary>Loads the step images of every test's walkthrough (a missing picture shows "Image missing"); a second call replaces one still running.</summary>
    public Task LoadWalkthroughImagesAsync() => Task.WhenAll(Walkthrough.Select(entry => entry.LoadImagesAsync()));

    /// <summary>Lets go of every loaded step image (the dialog has closed).</summary>
    private void ReleaseWalkthroughImages()
    {
        StopPageTimer();
        foreach (var entry in Walkthrough) entry.ReleaseImages();
    }

    /// <summary>Opens a step image full size in the document viewer, over the testing dialog.</summary>
    internal void OpenStepImage(string title, string file)
    {
        var viewer = new DocumentViewerViewModel(InnerDialog, title, file);
        InnerDialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    // ------------------------------------------------------------------ navigation

    /// <summary>Raised to ask the view to scroll a tab to an entry (the tab and the entry's index).</summary>
    public event Action<int, int>? ScrollRequested;

    internal void ShowWalkthrough(int index)
    {
        SelectedTabIndex = WalkthroughTab;
        ScrollRequested?.Invoke(WalkthroughTab, index);
    }

    /// <summary>Shows a test card on the Tests tab: selects its group tab, then scrolls to it (the index is in <see cref="Tests"/>).</summary>
    internal void ShowTest(int index)
    {
        SelectedTabIndex = TestsTab;
        if (index < 0 || index >= Tests.Count) return;
        var entry = Tests[index];
        SelectGroupOf(entry);
        var shown = VisibleTests.ToList().IndexOf(entry);
        if (shown >= 0) ScrollRequested?.Invoke(TestsTab, shown);
    }

    // ------------------------------------------------------------------ saving and exporting

    /// <summary>The session as currently entered (not saved).</summary>
    public TestSession BuildSession(string status)
    {
        var session = new TestSession
        {
            Id = _sessionId,
            RetestOfSessionId = _retestOfSessionId,
            AmendmentReason = string.IsNullOrWhiteSpace(AmendmentReason) ? null : AmendmentReason.Trim(),
            UnitId = Unit.id ?? 0,
            UnitType = Protocol.UnitType,
            ProtocolName = Protocol.Name,
            ProtocolVersion = Protocol.Version,
            TestDate = (TestDate ?? DateTime.Today).Date,
            TestType = string.IsNullOrWhiteSpace(TestType) ? "Other" : TestType,
            Physicist = Physicist?.Trim(),
            Status = status,
            Notes = SessionNotes,
            CreatedDate = _existing?.CreatedDate,
            // The stored version and signature, so an exported report shows them (saving sets them again from the database).
            Version = _existing?.Version ?? 1,
            SignedBy = _existing?.SignedBy,
            SignedCredentials = _existing?.SignedCredentials,
            SignedDate = _existing?.SignedDate,
            SuiteVersionId = _stamp?.SuiteVersionId,
            ReleaseId = _stamp?.ReleaseId,
            OverrideMake = _stamp?.OverrideMake,
            OverrideModel = _stamp?.OverrideModel,
            AssignmentSource = _stamp?.AssignmentSource,
            ReportTemplate = _stamp?.ReportTemplate,
            TemplateVersionID = _stamp?.TemplateVersionID,
            UnitAttributes = _stamp?.UnitAttributes,
            CarriedResults = _carried,
            CarriedFromDate = _carriedFrom
        };
        session.Results.AddRange(Tests.Select(t => t.ToResult()));
        session.Results.AddRange(_archived);
        session.Instruments = Instruments.Where(i => i.IsSelected).Select(i => i.ToSessionInstrument()).ToList();
        session.OverallResult = TestStatus.Overall(session.Results.Select(r => r.Status));
        return session;
    }

    /// <summary>The saved session (after a successful save).</summary>
    public TestSession? Result { get; private set; }

    [RelayCommand]
    private void SaveDraft() => Save(TestSession.Draft);

    [RelayCommand(CanExecute = nameof(CanCompletePages))]
    private void Complete() => Save(TestSession.Complete);

    private bool Save(string status)
    {
        if (IsTrial) return false;
        if (!Persist(status)) return false;
        CrashHandler.UnregisterDraftSaver(this);
        IsClosed = true;
        ReleaseWalkthroughImages();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
        return true;
    }

    /// <summary>Validates and stores the session without closing the dialog; false (with a message) when it can't be saved.</summary>
    private bool Persist(string status)
    {
        if (IsReadOnly || IsTrial) return false;
        if ((status == TestSession.Complete || IsSigned) && HasPageConflicts) return false;
        PageTimerTick();
        ValidationMessage = null;   // a message from an earlier attempt must not outlive the problem it described
        if (Unit.id is null)
        {
            ValidationMessage = "The unit has not been saved.";
            return false;
        }

        if (TestDate is null)
        {
            ValidationMessage = "Enter the test date as yyyy-mm-dd.";
            return false;
        }

        if (IsSigned && string.IsNullOrWhiteSpace(AmendmentReason))
        {
            ValidationMessage = "This test is signed. Enter the reason for the change to save it as an amendment.";
            return false;
        }

        try
        {
            var session = BuildSession(IsSigned ? TestSession.Complete : status);
            PreparePageSave(session);
            TestManager.SaveSession(session);
            RecordPageSave(session);
            _sessionId = session.Id;
            if (session.RetestOfSessionId is { } original && session.IsComplete)
                TestIssues.LinkRetest(original, session.Id!.Value);
            Result = session;
            _savedState = CurrentState();
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or InvalidOperationException)
        {
            ValidationMessage = $"Could not save the test: {e.Message}";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Called by <see cref="CrashHandler"/> after an unexpected error: saves what has been entered as a draft
    /// (a completed test is never turned back into a draft). Returns a description, or null when nothing was saved.
    /// </summary>
    internal string? SaveDraftAfterError()
    {
        if (IsReadOnly || IsTrial || Unit.id is null || _existing is { IsComplete: true } || IsSigned) return null;
        var session = BuildSession(TestSession.Draft);
        TestManager.SaveSession(session);
        _sessionId = session.Id;
        return $"{ExportService.UnitLabel(Unit)}, {session.TestDateDisplay}";
    }

    [RelayCommand]
    private async Task ExportPdf(Control? anchor)
    {
        if (IsTrial) return;
        try
        {
            var session = BuildSession(_existing?.Status ?? TestSession.Draft);
            // The dialog's export is always a client copy (it has no Internal Copy tick) and uses the session's stamped template version.
            var saved = await ExportService.SaveAsync(anchor, "Export test report",
                TestReportService.DefaultFileName(Site, Unit, session), ExportService.PdfFile,
                () => CreateExportPdfAsync(session));
            if (saved is not null) ValidationMessage = $"Report saved: {saved}";
        }
        catch (Exception e)
        {
            ValidationMessage = $"Could not create the report: {e.Message}";
        }
    }

    /// <summary>The dialog's export PDF: always a client copy, on the session's stamped template version.</summary>
    internal Task<byte[]> CreateExportPdfAsync(TestSession session) =>
        TestReportService.GeneratePdfAsync(Site, Unit, session, new RenderOptions(ClientCopy: true), CancellationToken.None);

    [RelayCommand]
    private void Cancel() => RequestClose();

    /// <summary>True when something entered differs from what was last saved (or, if never saved, from what the dialog opened with) and can still be saved.</summary>
    public bool HasUnsavedChanges => !IsReadOnly && !IsTrial && !IsClosed && _savedState != CurrentState();

    /// <summary>True once the dialog has been closed.</summary>
    internal bool IsClosed { get; private set; }

    /// <summary>True while the question about unsaved changes is showing.</summary>
    internal bool IsConfirmingClose { get; private set; }

    /// <summary>A completed test stays complete when saved from the question: only a new test or a draft is saved as a draft.</summary>
    private bool KeepsComplete => IsSigned || _existing is { IsComplete: true };

    /// <summary>The save button of the question about unsaved changes.</summary>
    internal string CloseSaveText => KeepsComplete ? CompleteText : "Save Draft";

    /// <summary>
    /// Closes the testing dialog. With unsaved changes it asks first whether to save them, discard them or stay;
    /// <paramref name="afterClose"/> runs once the dialog has really closed (the window's close button uses it).
    /// </summary>
    public void RequestClose(Action? afterClose = null)
    {
        if (IsConfirmingClose) return;
        if (!HasUnsavedChanges)
        {
            CloseWithoutSaving();
            afterClose?.Invoke();
            return;
        }

        IsConfirmingClose = true;
        _afterClose = afterClose;
        InnerDialog.CreateDialog("Save your changes?", "The changes to this test session will be lost if you discard them.")
            .WithPrimaryButton(CloseSaveText, () =>
            {
                InnerDialog.Close(true);
                SaveAndClose();
            })
            .WithSecondaryButton("Discard", () =>
            {
                InnerDialog.Close(true);
                DiscardAndClose();
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () =>
            {
                InnerDialog.Close(false);
                KeepEditing();
            })
            .Show();
    }

    /// <summary>The answer Save: saves and closes. If it can't be saved (for example no reason for an amendment) the dialog stays open with the message.</summary>
    internal void SaveAndClose()
    {
        IsConfirmingClose = false;
        var afterClose = _afterClose;
        _afterClose = null;
        if (Save(KeepsComplete ? TestSession.Complete : TestSession.Draft)) afterClose?.Invoke();
    }

    /// <summary>The answer Discard: closes without saving.</summary>
    internal void DiscardAndClose()
    {
        IsConfirmingClose = false;
        var afterClose = _afterClose;
        _afterClose = null;
        CloseWithoutSaving();
        afterClose?.Invoke();
    }

    /// <summary>The answer Cancel: stays in the dialog with everything as entered.</summary>
    internal void KeepEditing()
    {
        IsConfirmingClose = false;
        _afterClose = null;
    }

    private void CloseWithoutSaving()
    {
        StopPageTimer();
        CrashHandler.UnregisterDraftSaver(this);
        IsClosed = true;
        ReleaseWalkthroughImages();
        _dialog.Close(this);
    }

    /// <summary>What can be saved, in a form that can be compared. Empty text counts as nothing entered.</summary>
    private string CurrentState()
    {
        static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
        return JsonSerializer.Serialize(new
        {
            TestDateText,
            TestType,
            Physicist = Text(Physicist),
            Notes = Text(SessionNotes),
            Reason = Text(AmendmentReason),
            Tests = Tests.Select(t => new
            {
                t.Definition.Id,
                Inputs = t.Values().Where(v => !string.IsNullOrWhiteSpace(v.Value)).OrderBy(v => v.Key, StringComparer.Ordinal).ToList(),
                Notes = Text(t.Notes),
                t.NotPerformed
            }).ToList(),
            Instruments = Instruments.Where(i => i.IsSelected).Select(i => i.ToSessionInstrument()).ToList()
        });
    }
}

/// <summary>A result a retest reads from the original test session: shown read-only, labelled with the date of that test.</summary>
public sealed class CarriedResultViewModel
{
    public CarriedResultViewModel(TestResult result, DateTime? fromDate)
    {
        Name = result.TestName;
        ResultText = $"{TestFormat.Number(result.ResultValue, result.Decimals)} {result.ResultUnit}".Trim();
        Status = result.Status ?? TestStatus.Incomplete;
        FromText = fromDate is { } date
            ? $"from the {date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)} test"
            : "from the original test";
    }

    /// <summary>The name of the test.</summary>
    public string Name { get; }

    /// <summary>The stored result with its unit.</summary>
    public string ResultText { get; }

    /// <summary>The stored result status.</summary>
    public string Status { get; }

    /// <summary>The label: "from the &lt;date&gt; test".</summary>
    public string FromText { get; }

    /// <summary>The whole line shown in the testing dialog.</summary>
    public string Text => $"{Name}: {ResultText} ({Status}), {FromText}";
}

/// <summary>One test in the testing dialog: its inputs, live result and notes.</summary>
public partial class TestEntryViewModel : ObservableObject
{
    private readonly TestSessionEditorViewModel _owner;

    public TestEntryViewModel(TestSessionEditorViewModel owner, TestDefinition definition, int index, TestResult? stored,
        bool isFirstInSection, TestResult? previous = null, SuiteTest? suiteTest = null, bool? notPerformed = null)
    {
        _owner = owner;
        SuiteTest = suiteTest;
        Definition = definition;
        Index = index;
        IsFirstInSection = isFirstInSection;
        _notes = stored?.Notes;
        _notPerformed = notPerformed ?? (stored?.Status == TestStatus.NotPerformed);
        PreviousValue = previous?.ResultValue;
        PreviousStatus = previous?.Status;

        var values = stored?.Inputs ?? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var first = true;
        foreach (var input in definition.Inputs)
        {
            // A suite test has a target wherever an input has a nominal value; a protocol's method decides for the whole test.
            Inputs.Add(new TestInputViewModel(this, definition, input, values, first,
                suiteTest is null ? null : !suiteTest.IsChecklist && input.Nominal is not null,
                suiteTest?.Inputs.FirstOrDefault(i => string.Equals(i.Id, input.Id, StringComparison.OrdinalIgnoreCase))));
            first = false;
        }

        Evaluate();
    }

    /// <summary>This test's result at the previous completed test (null when there was none or it had no value).</summary>
    public double? PreviousValue { get; }

    public string? PreviousStatus { get; }

    public bool HasPrevious => PreviousValue is not null || PreviousStatus is not null;

    public string PreviousText => HasPrevious ? $"Previous: {PreviousShortText}" : string.Empty;

    /// <summary>The previous value without its label ("0.40 HU", or the previous status): the card labels it itself.</summary>
    public string PreviousShortText => PreviousValue is { } v
        ? $"{Definition.FormatResult(v)} {Definition.ResultUnit}".Trim()
        : PreviousStatus ?? string.Empty;

    /// <summary>
    /// The test card is one row: a single input with one reading and no target, so its box sits in the card's row
    /// beside the limits and the result (layout only).
    /// </summary>
    public bool IsSingleRow => Inputs.Count == 1 && !Inputs[0].IsMultiReading && !Inputs[0].HasTarget;

    /// <summary>The card lists its inputs as one compact line each, under the card's row (layout only).</summary>
    public bool HasReadingLines => Inputs.Count > 0 && !IsSingleRow;

    /// <summary>
    /// The result moved more than 10 % from the previous test. Still judged against the limits: this only asks for a
    /// second look, because a large change within limits is often drift, a set-up difference or a typo.
    /// </summary>
    public bool IsSharpChange => !IsChecklist && TestSessionFactory.IsSharpChange(PreviousValue, Evaluation.Value);

    public string ChangeText => IsSharpChange && PreviousValue is { } p && Evaluation.Value is { } v && Math.Abs(p) > double.Epsilon
        ? $"Changed {(v - p) / Math.Abs(p):+0%;-0%} since the previous test: check the set-up and the reading"
        : string.Empty;

    /// <summary>
    /// Copies the stored readings of an earlier result into the readings that are still empty, matching by input id and
    /// reading index (an "n" input grows as needed). Returns how many were filled.
    /// </summary>
    internal int FillFrom(TestResult earlier)
    {
        var filled = 0;
        foreach (var input in Inputs)
        {
            var copied = 0;
            var slots = input.IsOpenEnded ? ReadingKeys.MaxOpenReadings : input.Readings.Count;
            for (var index = 1; index <= slots; index++)
            {
                var value = input.EarlierReading(earlier, index);
                if (string.IsNullOrWhiteSpace(value)) continue;
                if (input.ReadingAt(index) is not { } reading || !reading.IsEmpty) continue;
                reading.Value = value;
                copied++;
            }

            if (copied > 0 && SuiteTest is not null && input.HasTarget &&
                earlier.Inputs.TryGetValue(TestEvaluator.TargetKey(input.Input.Id), out var target) && !string.IsNullOrWhiteSpace(target))
                input.Target = target;
            filled += copied;
        }

        return filled;
    }

    public TestDefinition Definition { get; }
    public int Index { get; }
    public bool IsFirstInSection { get; }
    public string Section => Definition.Section;
    public string SectionHeader => Definition.Section.ToUpperInvariant();
    public string Name => Definition.Name;
    public string Number => (Index + 1).ToString(CultureInfo.CurrentCulture);
    public string? Criteria => Definition.Criteria;
    public string? Reference => Definition.Reference;
    public bool HasReference => !string.IsNullOrWhiteSpace(Definition.Reference);

    /// <summary>The limits in words: evaluated ones for a suite test that has them, else the definition's.</summary>
    public string LimitText
    {
        get
        {
            if (SuiteResult is { } result && (result.LimitMin is not null || result.LimitMax is not null))
                return TestFormat.Limits(result.LimitMin, result.LimitMax, Definition.Decimals, Definition.ResultUnit, IsChecklist);
            if (!string.IsNullOrWhiteSpace(SuiteTest?.Limits?.Pass) && !string.IsNullOrWhiteSpace(Criteria)) return Criteria;
            return IsInformational ? string.Empty : Definition.LimitText;
        }
    }

    /// <summary>True for an Informational test: a value and no limits, shown as Recorded.</summary>
    public bool IsInformational => SuiteTest?.IsInformational == true;

    /// <summary>False for an Informational test, which has no limits to show.</summary>
    public bool HasLimits => !IsInformational;

    /// <summary>The suite test behind this entry; null on the protocol path.</summary>
    public SuiteTest? SuiteTest { get; }

    /// <summary>The latest result from the formula engine; null on the protocol path.</summary>
    public SuiteTestResult? SuiteResult { get; private set; }

    /// <summary>True when the test is Not performed only because a test it needs was not performed. It clears when that test gets a result.</summary>
    public bool IsPropagatedNotPerformed => SuiteResult?.PropagatedFrom is not null || SuiteResult?.NotApplicable == true;

    /// <summary>Why the test is Not performed when it was propagated (the E307 message), or empty.</summary>
    public string NotPerformedReason => IsPropagatedNotPerformed ? Evaluation.Detail : string.Empty;

    /// <summary>Takes the formula engine's result for this test.</summary>
    internal void ApplySuiteResult(SuiteTestResult result)
    {
        SuiteResult = result;
        Evaluation = result.Evaluation;
        OnPropertyChanged(nameof(LimitText));
        OnPropertyChanged(nameof(IsPropagatedNotPerformed));
        OnPropertyChanged(nameof(NotPerformedReason));
        OnPropertyChanged(nameof(AppliesNotice));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(HasDetail));
    }

    public bool IsChecklist => Definition.IsChecklist;
    public bool HasTargets => SuiteTest is null ? Definition.HasTargets : Inputs.Any(i => i.HasTarget);
    public bool CanEdit => _owner.CanEdit;
    public bool IsReadOnly => _owner.IsReadOnly;

    public ObservableCollection<TestInputViewModel> Inputs { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNotes), nameof(ShowAddNote))] private string? _notes;
    [ObservableProperty] private bool _notPerformed;

    partial void OnNotPerformedChanged(bool value) { _owner.RefreshAllPageVisibility(); Evaluate(); }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(ResultText), nameof(Detail), nameof(HasDetail), nameof(IsPass),
        nameof(IsFail), nameof(IsRecorded), nameof(IsPending), nameof(IsSharpChange), nameof(ChangeText))]
    private TestEvaluation _evaluation = new(null, TestStatus.Incomplete, string.Empty);

    public string Status => Evaluation.Status;
    public bool IsPass => Status == TestStatus.Pass;
    public bool IsFail => Status == TestStatus.Fail;

    /// <summary>The test has a value and no pass/fail judgement (shown with the Recorded badge).</summary>
    public bool IsRecorded => Status == TestStatus.Recorded;

    public bool IsPending => !IsPass && !IsFail && !IsRecorded;

    public string ResultText => Evaluation.Value is { } v
        ? $"{Definition.FormatResult(v)} {Definition.ResultUnit}".Trim()
        : IsChecklist ? Evaluation.Detail : "—";

    public string Detail => IsChecklist || IsPropagatedNotPerformed ? string.Empty : Evaluation.Detail;
    public bool HasDetail => Detail.Length > 0;

    internal void Evaluate()
    {
        if (SuiteTest is not null)
        {
            _owner.ReevaluateFrom(this);
            return;
        }

        Evaluation = TestEvaluator.Evaluate(Definition, Values(), NotPerformed);
        _owner.UpdateSummary();
    }

    internal Dictionary<string, string?> Values()
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in Inputs) input.WriteTo(values);
        _owner.AppendPageValues(this, values);
        return values;
    }

    [RelayCommand]
    private void ShowWalkthrough() => _owner.ShowWalkthrough(Index);

    public TestResult ToResult()
    {
        if (SuiteResult is { } suiteResult)
            return new TestResult
            {
                TestId = Definition.Id,
                TestName = Definition.Name,
                Section = Definition.Section,
                Method = Definition.Method,
                ResultValue = suiteResult.StoredValue,
                ResultUnit = Definition.ResultUnit,
                Decimals = Definition.Decimals,
                Status = suiteResult.Evaluation.Status,
                LimitMin = suiteResult.LimitMin,
                LimitMax = suiteResult.LimitMax,
                Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim(),
                Inputs = Values()
            };

        var evaluation = TestEvaluator.Evaluate(Definition, Values(), NotPerformed);
        return new TestResult
        {
            TestId = Definition.Id,
            TestName = Definition.Name,
            Section = Definition.Section,
            Method = Definition.Method,
            ResultValue = evaluation.Value is { } v ? Math.Round(v, Math.Clamp(Definition.Decimals + 2, 0, 8)) : null,
            ResultUnit = Definition.ResultUnit,
            Decimals = Definition.Decimals,
            Status = evaluation.Status,
            LimitMin = Definition.Limits?.Min,
            LimitMax = Definition.Limits?.Max,
            Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim(),
            Inputs = Values()
        };
    }
}

/// <summary>
/// One input of a test: a reading (or several, for a multi-reading input) or a checklist item. A single-reading input has
/// one <see cref="ReadingViewModel"/>; a fixed-count input has that many; an "n" input has one box more than it has
/// filled, up to <see cref="ReadingKeys.MaxOpenReadings"/>.
/// </summary>
public partial class TestInputViewModel : ObservableObject
{
    private readonly TestEntryViewModel _entry;

    public TestInputViewModel(TestEntryViewModel entry, TestDefinition test, TestInput input,
        IReadOnlyDictionary<string, string?> stored, bool isFirst = false, bool? hasTarget = null, SuiteInput? suiteInput = null)
    {
        _entry = entry;
        IsFirst = isFirst;
        Input = input;
        IsChecklist = test.IsChecklist;
        HasTarget = hasTarget ?? test.HasTargets;
        // A checklist item is always a single answer.
        SuiteInput = IsChecklist ? null : suiteInput;
        _target = stored.TryGetValue(TestEvaluator.TargetKey(input.Id), out var t) && !string.IsNullOrWhiteSpace(t)
            ? t
            : input.Nominal?.ToString(CultureInfo.CurrentCulture);

        if (SuiteInput is { IsMultiReading: true } multi)
        {
            var slots = ReadingKeys.ReadList(multi, stored);
            for (var i = 0; i < slots.Count; i++) Readings.Add(new ReadingViewModel(this, i + 1, slots[i]));
            if (Readings.Count == 0) Readings.Add(new ReadingViewModel(this, 1, null));
            if (IsOpenEnded && !IsReadOnly) KeepOneEmptyReading();
        }
        else
        {
            Readings.Add(new ReadingViewModel(this, 1, stored.TryGetValue(input.Id, out var v) ? v : null));
        }
    }

    public TestInput Input { get; }

    /// <summary>The suite input behind this one, with its reading rule; null on the protocol path and for a checklist item.</summary>
    public SuiteInput? SuiteInput { get; }

    /// <summary>One reading box per slot, in order. A single-reading input has exactly one.</summary>
    public ObservableCollection<ReadingViewModel> Readings { get; } = new();

    /// <summary>True when the input takes more than one reading (a fixed count or "n").</summary>
    public bool IsMultiReading => SuiteInput?.IsMultiReading == true;

    /// <summary>True for an "n" input: as many readings as are entered, up to 50.</summary>
    public bool IsOpenEnded => SuiteInput?.IsOpenEnded == true;

    /// <summary>The test this reading belongs to (its live result and limits are shown beside the first reading).</summary>
    public TestEntryViewModel Entry => _entry;

    /// <summary>The first reading of its test: the result, limits and previous value are shown on this row.</summary>
    public bool IsFirst { get; }

    public string Label => Input.Label;
    public string? Unit => Input.Unit;

    /// <summary>"Mean CT number (HU)": the label of the reading box on a one-row test card.</summary>
    public string LabelWithUnit => string.IsNullOrWhiteSpace(Unit) ? Label : $"{Label} ({Unit})";
    public bool IsChecklist { get; }
    public bool IsNumeric => !IsChecklist;

    /// <summary>A numeric input with a single reading: shown as the one box beside its label.</summary>
    public bool IsSingleNumeric => IsNumeric && !IsMultiReading;

    public bool HasTarget { get; }
    public bool CanEdit => _entry.CanEdit;
    public bool IsReadOnly => _entry.IsReadOnly;
    public IReadOnlyList<string> Choices => TestStatus.ItemChoices;

    public string ValuePlaceholder => Input.Nominal is { } n && !HasTarget
        ? $"e.g. {n.ToString(CultureInfo.CurrentCulture)}"
        : "Reading";

    /// <summary>The reading (numeric tests) or Pass / Fail / N/A (checklists) of a single-reading input; the first reading of a multi-reading one.</summary>
    public string? Value
    {
        get => Readings[0].Value;
        set => Readings[0].Value = value;
    }

    /// <summary>The target to compare with (pre-filled from the protocol; can be changed).</summary>
    [ObservableProperty] private string? _target;

    /// <summary>True when something that isn't a number was typed in any reading.</summary>
    public bool IsInvalid => IsNumeric && Readings.Any(r => r.IsInvalid);

    /// <summary>True while the input still needs a reading: a reading is empty, or (for "n") none has a value yet.</summary>
    public bool NeedsReading => IsOpenEnded ? Readings.All(r => r.IsEmpty) || HasHole() : Readings.Any(r => r.IsEmpty);

    // An "n" input with an empty box before its last reading is incomplete (a hole), as the evaluator treats it.
    private bool HasHole()
    {
        var last = Readings.Count - 1;
        while (last >= 0 && Readings[last].IsEmpty) last--;
        for (var i = 0; i < last; i++)
            if (Readings[i].IsEmpty) return true;
        return false;
    }

    /// <summary>The first empty reading, or null when every box has a value.</summary>
    public ReadingViewModel? FirstEmptyReading() => Readings.FirstOrDefault(r => r.IsEmpty);

    /// <summary>
    /// Reading <paramref name="index"/> (1-based). An "n" input grows to hold it (up to 50); null when the input has no such reading.
    /// </summary>
    internal ReadingViewModel? ReadingAt(int index)
    {
        if (index < 1) return null;
        if (IsOpenEnded)
            while (Readings.Count < index && Readings.Count < ReadingKeys.MaxOpenReadings)
                Readings.Add(new ReadingViewModel(this, Readings.Count + 1, null));
        return index <= Readings.Count ? Readings[index - 1] : null;
    }

    /// <summary>The stored text of reading <paramref name="index"/> in an earlier result (a single reading is the plain id, others <c>id#n</c>), or null.</summary>
    internal string? EarlierReading(TestResult earlier, int index)
    {
        var plain = earlier.Inputs.TryGetValue(Input.Id, out var p) ? p : null;
        if (!IsMultiReading) return plain ?? (earlier.Inputs.TryGetValue(ReadingKeys.Key(Input.Id, 1), out var first) && index == 1 ? first : null);
        if (earlier.Inputs.TryGetValue(ReadingKeys.Key(Input.Id, index), out var value) && !string.IsNullOrWhiteSpace(value)) return value;
        return index == 1 ? plain : null;
    }

    /// <summary>A reading box changed: an "n" input adds or drops its trailing empty box, then the test is evaluated again.</summary>
    internal void ReadingChanged(ReadingViewModel reading)
    {
        if (IsOpenEnded) KeepOneEmptyReading();
        if (reading.Index == 1) OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(IsInvalid));
        OnPropertyChanged(nameof(NeedsReading));
        _entry.Evaluate();
    }

    /// <summary>An "n" input shows exactly one empty box after its last reading, up to the maximum.</summary>
    private void KeepOneEmptyReading()
    {
        while (Readings.Count > 1 && Readings[^1].IsEmpty && Readings[^2].IsEmpty) Readings.RemoveAt(Readings.Count - 1);
        if (!Readings[^1].IsEmpty && Readings.Count < ReadingKeys.MaxOpenReadings)
            Readings.Add(new ReadingViewModel(this, Readings.Count + 1, null));
    }

    partial void OnTargetChanged(string? value) => _entry.Evaluate();

    /// <summary>
    /// Writes the readings under their flat keys: <c>id</c> for a single reading, <c>id#n</c> for a multi-reading input
    /// (empty boxes are left out, so an "n" input stores nothing above its highest reading). A number is written with a
    /// '.' decimal point whatever culture it was typed in.
    /// </summary>
    internal void WriteTo(Dictionary<string, string?> values)
    {
        for (var i = 0; i < Readings.Count; i++)
        {
            var text = Readings[i].Value;
            if (string.IsNullOrWhiteSpace(text)) continue;
            var key = IsMultiReading ? ReadingKeys.Key(Input.Id, i + 1) : Input.Id;
            values[key] = IsNumeric ? NormalizeNumber(text) : text.Trim();
        }

        if (!HasTarget || string.IsNullOrWhiteSpace(Target)) return;
        // Only store a target that differs from the protocol's, so protocol corrections still apply.
        if (Input.Nominal is { } nominal && TestFormat.TryParse(Target, out var t) && Math.Abs(t - nominal) < 1e-12) return;
        values[TestEvaluator.TargetKey(Input.Id)] = NormalizeNumber(Target);
    }

    /// <summary>
    /// A typed number as it is stored and evaluated: the text itself when it already reads the same with a '.' decimal
    /// point, else the number the current culture read (de-DE "1,5" becomes "1.5"). Text that is not a number is kept as
    /// typed, and never reads as a number later (en-US "1,5" is not 15).
    /// </summary>
    internal static string NormalizeNumber(string text)
    {
        var trimmed = text.Trim();
        if (!TestFormat.TryParse(trimmed, out var number)) return trimmed;
        if (ReadingKeys.ParseNumber(trimmed) is { } invariant && invariant == number) return trimmed;
        return number.ToString("R", CultureInfo.InvariantCulture);
    }
}

/// <summary>One reading box of an input: the text typed, which is checked and stored with the input's other readings.</summary>
public sealed partial class ReadingViewModel : ObservableObject
{
    internal ReadingViewModel(TestInputViewModel input, int index, string? value)
    {
        Input = input;
        Index = index;
        _value = value;
    }

    /// <summary>The input this reading belongs to.</summary>
    public TestInputViewModel Input { get; }

    /// <summary>The 1-based position of the reading in its input (the n of the key <c>id#n</c>).</summary>
    public int Index { get; }

    public bool CanEdit => Input.CanEdit;
    public bool IsReadOnly => Input.IsReadOnly;

    /// <summary>The hint in an empty box: "Reading 2" for a multi-reading input, else the input's own hint.</summary>
    public string Placeholder => Input.IsMultiReading ? $"Reading {Index}" : Input.ValuePlaceholder;

    /// <summary>The text typed in this box.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsInvalid), nameof(IsEmpty))]
    private string? _value;

    /// <summary>True when nothing has been typed in this box.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Value);

    /// <summary>True when something that isn't a number was typed.</summary>
    public bool IsInvalid => Input.IsNumeric && !IsEmpty && !TestFormat.TryParse(Value, out _);

    partial void OnValueChanged(string? value) => Input.ReadingChanged(this);
}

/// <summary>
/// One step of a walkthrough as the testing dialog (and the designer preview and View Suite) shows it: its number, text, step image and caption.
/// The step image arrives later than the step: <see cref="Image"/> is null until the entry has loaded it, and a picture whose file is gone
/// shows <see cref="IsImageMissing"/> instead.
/// </summary>
public sealed partial class WalkthroughStepDisplay : ObservableObject
{
    private Func<ContentImageStore>? _store;
    private Action<string, string>? _openViewer;

    /// <summary>Creates the display of one step.</summary>
    /// <param name="number">The step's place in the walkthrough, counting from 1.</param>
    /// <param name="text">What to do; null or blank for a step that has only a picture.</param>
    /// <param name="imagePath">The stored path of the step image, or null when the step has none.</param>
    /// <param name="caption">The caption shown under the step image, or null.</param>
    public WalkthroughStepDisplay(int number, string? text, string? imagePath, string? caption)
    {
        Number = number;
        Text = text;
        ImagePath = imagePath;
        Caption = caption;
    }

    /// <summary>The step's place in the walkthrough, counting from 1.</summary>
    public int Number { get; }

    /// <summary>What to do; null or blank for a step that has only a picture.</summary>
    public string? Text { get; }

    /// <summary>The stored path of the step image, or null when the step has none.</summary>
    public string? ImagePath { get; }

    /// <summary>The caption shown under the step image, or null.</summary>
    public string? Caption { get; }

    /// <summary>True when the step has text to show.</summary>
    public bool HasText => !string.IsNullOrWhiteSpace(Text);

    /// <summary>True when the step names a step image (the file may still be missing).</summary>
    public bool HasImage => !string.IsNullOrWhiteSpace(ImagePath);

    /// <summary>True when there is a caption to show: a caption belongs to a step image, so a step without one shows none.</summary>
    public bool HasCaption => HasImage && !string.IsNullOrWhiteSpace(Caption);

    /// <summary>The loaded step image; null until it has been loaded, or when it is missing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImageLoading), nameof(HasBitmap))]
    private Bitmap? _image;

    /// <summary>True when the step names a step image whose file is absent or can't be read ("Image missing").</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImageLoading))]
    private bool _isImageMissing;

    /// <summary>True when the step image is still being loaded: it has a picture that is neither loaded nor missing yet.</summary>
    public bool IsImageLoading => HasImage && Image is null && !IsImageMissing;

    /// <summary>True when the step image has been loaded and can be drawn.</summary>
    public bool HasBitmap => Image is not null;

    /// <summary>Where the entry that owns this step looks up the image file, and what it uses to open the picture full size.</summary>
    internal void Attach(Func<ContentImageStore> store, Action<string, string>? openViewer)
    {
        _store = store;
        _openViewer = openViewer;
    }

    /// <summary>Sets the opener of the picture (the testing dialog shows it in the document viewer).</summary>
    internal void SetOpener(Action<string, string>? openViewer) => _openViewer = openViewer;

    /// <summary>Shows a loaded picture, or "Image missing" when there is none.</summary>
    internal void ShowImage(Bitmap? picture)
    {
        var old = Image;
        Image = picture;
        IsImageMissing = picture is null;
        if (!ReferenceEquals(old, picture)) old?.Dispose();
    }

    /// <summary>Lets go of the loaded picture (the testing dialog has closed).</summary>
    internal void ReleaseImage()
    {
        var old = Image;
        Image = null;
        old?.Dispose();
    }

    /// <summary>Opens the step image full size in the document viewer; does nothing when the step has no picture or its file is missing.</summary>
    [RelayCommand]
    private void OpenImage()
    {
        if (_openViewer is null || _store is null || !HasImage) return;
        if (_store().Resolve(ImagePath) is not { } file) return;
        _openViewer(HasCaption ? Caption! : $"Step {Number}", file);
    }
}

/// <summary>The walkthrough for one test, with the notes for this unit's make and model.</summary>
public sealed partial class WalkthroughEntryViewModel : ObservableObject
{
    /// <summary>What a walkthrough entry shows of its test when it has no <see cref="TestEntryViewModel"/> (the designer preview and View Suite).</summary>
    private sealed record PreviewData(string Number, string Name, bool IsFirstInSection, string Section, string? Criteria,
        string LimitText, string? Reference, string? ResultUnit);

    private readonly TestSessionEditorViewModel? _owner;
    private readonly TestEntryViewModel? _test;
    private readonly PreviewData? _preview;
    private readonly TestWalkthrough _walkthrough;
    private readonly SuiteTest? _suiteTest;
    private readonly Func<ContentImageStore> _store;
    private readonly Olympus_2.Models.Imaging.LatestOnly<byte[]?[]> _latest = new();
    private Task _poolRead = Task.CompletedTask;

    /// <summary>The latest pool read of the step image files (finished when none is running); a pure pool task, so tests may wait on it.</summary>
    internal Task PoolRead => _poolRead;
    private Action<string, string>? _imageOpener;
    private int _loadVersion;

    /// <summary>The walkthrough entry of a test in the testing dialog.</summary>
    public WalkthroughEntryViewModel(TestSessionEditorViewModel owner, TestEntryViewModel test, Units unit)
        : this(owner, test, null, test.Definition.Walkthrough, test.SuiteTest, unit, owner.SuiteConstants,
            () => owner.StepImageStore, owner.OpenStepImage)
    {
    }

    private WalkthroughEntryViewModel(TestSessionEditorViewModel? owner, TestEntryViewModel? test, PreviewData? preview,
        TestWalkthrough walkthrough, SuiteTest? suiteTest, Units unit, IReadOnlyList<SuiteConstant> constants,
        Func<ContentImageStore> store, Action<string, string>? imageOpener)
    {
        _owner = owner;
        _test = test;
        _preview = preview;
        _walkthrough = walkthrough;
        _suiteTest = suiteTest;
        _store = store;
        _imageOpener = imageOpener;
        var steps = new List<WalkthroughStepDisplay>();
        for (var i = 0; i < walkthrough.Steps.Count; i++)
        {
            var step = walkthrough.Steps[i];
            var display = new WalkthroughStepDisplay(i + 1, step?.Text, step?.Image, step?.Caption);
            display.Attach(store, imageOpener);
            steps.Add(display);
        }
        Steps = steps;
        UnitNotes = walkthrough.ManufacturerNotes.Where(n => n.AppliesTo(unit.Make, unit.Model))
            .Select(n => $"{n.Heading}: {n.Note}").ToList();
        OtherNotes = walkthrough.ManufacturerNotes.Where(n => !n.AppliesTo(unit.Make, unit.Model))
            .Select(n => $"{n.Heading}: {n.Note}").ToList();
        UnitNotesHeader = $"FOR THIS UNIT ({ExportService.UnitLabel(unit).ToUpperInvariant()})";
        CalculationSymbols = new SuiteTestSymbols(suiteTest?.Inputs ?? new List<SuiteInput>(), constants);
        // The limits follow the test's result, so the block's limits line follows LimitText.
        if (test is not null)
            test.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(TestEntryViewModel.LimitText)) return;
                OnPropertyChanged(nameof(CalculationLimits));
                OnPropertyChanged(nameof(HasCalculationLimits));
            };
    }

    /// <summary>
    /// The walkthrough entry of a suite test shown without a testing dialog (the test designer's preview and View Suite): it has no
    /// Back to test button (<see cref="CanGoBack"/> is false), and the number, name and section header come from the test.
    /// </summary>
    /// <param name="test">The suite test whose walkthrough is shown.</param>
    /// <param name="unit">The unit whose make and model pick the manufacturer notes that apply.</param>
    /// <param name="constants">The suite constants, for the symbols of the typeset formula.</param>
    /// <param name="store">Where the step images are read from; null for the walkthrough step image folder.</param>
    /// <param name="number">The test's number, counting from 1.</param>
    /// <param name="showSectionHeader">True to show the section header above the entry (the first test of a section).</param>
    public static WalkthroughEntryViewModel ForPreview(SuiteTest test, Units unit, IReadOnlyList<SuiteConstant> constants,
        ContentImageStore? store = null, int number = 1, bool showSectionHeader = false)
    {
        var images = store ?? new ContentImageStore(TestSessionEditorViewModel.StepImageFolder);
        var preview = new PreviewData(number.ToString(CultureInfo.CurrentCulture), test.Name, showSectionHeader,
            (test.Section ?? string.Empty).ToUpperInvariant(), test.Criteria, test.IsInformational ? string.Empty : test.Criteria ?? string.Empty,
            test.Reference, test.ResultUnit);
        return new WalkthroughEntryViewModel(null, null, preview, test.Walkthrough ?? new TestWalkthrough(), test, unit, constants,
            () => images, null);
    }

    /// <summary>The test's entry on the Tests tab; null for a preview made with <see cref="ForPreview"/>, which has no testing dialog.</summary>
    public TestEntryViewModel Test => _test!;

    /// <summary>True when the entry has a testing dialog to go back to, so the Back to test button shows.</summary>
    public bool CanGoBack => _owner is not null;

    /// <summary>Opens a step image full size, given a title and the picture's file; the testing dialog sets it to the document viewer. Null: pictures don't open.</summary>
    public Action<string, string>? ImageOpener
    {
        get => _imageOpener;
        set
        {
            _imageOpener = value;
            foreach (var step in Steps) step.SetOpener(value);
        }
    }

    public string Number => _test?.Number ?? _preview!.Number;
    public string Name => _test?.Name ?? _preview!.Name;
    public bool IsFirstInSection => _test?.IsFirstInSection ?? _preview!.IsFirstInSection;
    public string SectionHeader => _test?.SectionHeader ?? _preview!.Section;
    public string? Purpose => _walkthrough.Purpose;
    public bool HasPurpose => !string.IsNullOrWhiteSpace(Purpose);
    public IReadOnlyList<string> Equipment => _walkthrough.Equipment;
    public bool HasEquipment => Equipment.Count > 0;
    public string EquipmentText => string.Join(" · ", Equipment);

    /// <summary>The numbered steps: number, text, step image and caption.</summary>
    public IReadOnlyList<WalkthroughStepDisplay> Steps { get; }
    public bool HasSteps => Steps.Count > 0;
    public IReadOnlyList<string> Notes => _walkthrough.Notes;
    public bool HasNotes => Notes.Count > 0;
    public string UnitNotesHeader { get; }
    public IReadOnlyList<string> UnitNotes { get; }
    public bool HasUnitNotes => UnitNotes.Count > 0;
    public IReadOnlyList<string> OtherNotes { get; }
    public bool HasOtherNotes => OtherNotes.Count > 0;

    private string? CriteriaOrNull => _test is not null ? _test.Criteria : _preview!.Criteria;
    private string LimitTextNow => _test is not null ? _test.LimitText : _preview!.LimitText;
    public string CriteriaText => $"Pass criteria: {CriteriaOrNull ?? LimitTextNow}";

    /// <summary>False when the test has no criteria to show (an Informational test), so the walkthrough hides the line.</summary>
    public bool HasCriteria => !string.IsNullOrWhiteSpace(CriteriaOrNull ?? LimitTextNow);
    public string? Reference => _test is not null ? _test.Reference : _preview!.Reference;
    public bool HasReference => !string.IsNullOrWhiteSpace(Reference);

    /// <summary>True when the walkthrough shows a Calculation block: a numeric suite test that has a formula. False for a checklist or any test with no formula, so the whole block is hidden.</summary>
    public bool HasCalculation => _suiteTest is { IsChecklist: false } suiteTest && !string.IsNullOrWhiteSpace(suiteTest.Formula);

    /// <summary>The formula of the resolved suite test (override layers already applied), for the typeset Calculation block; empty when there is none.</summary>
    public string CalculationFormula => HasCalculation ? _suiteTest!.Formula! : string.Empty;

    /// <summary>The symbols the typeset formula shows: each input's and suite constant's Symbol field.</summary>
    public IFormulaSymbols CalculationSymbols { get; }

    /// <summary>The result unit line of the Calculation block, such as "Result unit: mm Al"; empty when the test has no result unit.</summary>
    public string CalculationResultUnit
    {
        get
        {
            var unit = _test is not null ? _test.Definition.ResultUnit : _preview!.ResultUnit;
            return string.IsNullOrWhiteSpace(unit) ? string.Empty : $"Result unit: {unit}";
        }
    }

    /// <summary>True when the Calculation block shows a result unit line.</summary>
    public bool HasCalculationResultUnit => CalculationResultUnit.Length > 0;

    /// <summary>The limits line of the Calculation block, in the Tests tab's wording (for example "Limits: 2.5 to 3.5 mm Al"); empty for an Informational test, which has no limits.</summary>
    public string CalculationLimits => string.IsNullOrWhiteSpace(LimitTextNow) ? string.Empty : $"Limits: {LimitTextNow}";

    /// <summary>True when the Calculation block shows a limits line.</summary>
    public bool HasCalculationLimits => CalculationLimits.Length > 0;

    [RelayCommand]
    private void BackToTest()
    {
        if (_owner is not null && _test is not null) _owner.ShowTest(_test.Index);
    }

    // ------------------------------------------------------------------ step images

    /// <summary>How many times <see cref="LoadImagesAsync"/> was called (for tests).</summary>
    internal int ImageLoadRequests { get; private set; }

    /// <summary>How many loads got as far as showing their pictures; a load that a newer one replaced is not counted (for tests).</summary>
    internal int ImageLoadsApplied { get; private set; }

    /// <summary>
    /// Loads the step images: the files are read on the thread pool and each picture is made on the UI thread. A step whose file is
    /// missing (or whose folder is missing, or that can't be decoded) shows "Image missing"; nothing here throws. A second call replaces
    /// a load that is still running, so only the newest request shows its pictures.
    /// </summary>
    public async Task LoadImagesAsync()
    {
        ImageLoadRequests++;
        var version = Interlocked.Increment(ref _loadVersion);
        var pending = Steps.Where(s => s.HasImage).ToList();
        if (pending.Count == 0) return;

        var store = _store();
        var paths = pending.Select(s => s.ImagePath).ToList();
        bool isCurrent;
        byte[]?[] bytes;
        try
        {
            (isCurrent, bytes) = await _latest.Run(ct =>
            {
                var pool = Task.Run(() =>
                {
                    var read = new byte[]?[paths.Count];
                    for (var i = 0; i < paths.Count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        read[i] = store.ReadBytes(paths[i]);
                    }
                    return read;
                }, ct);
                _poolRead = pool;
                return pool;
            });
        }
        catch (OperationCanceledException)
        {
            return;   // a newer request replaced this one
        }

        // A newer request, or a close, may have come in while the files were being read.
        if (!isCurrent || version != Volatile.Read(ref _loadVersion)) return;
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Show(pending, bytes, version);
        else await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Show(pending, bytes, version));
    }

    private void Show(IReadOnlyList<WalkthroughStepDisplay> steps, byte[]?[] bytes, int version)
    {
        if (version != Volatile.Read(ref _loadVersion)) return;
        ImageLoadsApplied++;
        for (var i = 0; i < steps.Count; i++) steps[i].ShowImage(PictureOf(bytes[i]));
    }

    private static Bitmap? PictureOf(byte[]? bytes)
    {
        if (bytes is null) return null;
        try
        {
            return new Bitmap(new MemoryStream(bytes));
        }
        catch (ArgumentException)
        {
            return null;   // not a picture Avalonia can decode: shown as missing
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Lets go of the loaded pictures and discards the result of a load that is still running (the testing dialog has closed).</summary>
    public void ReleaseImages()
    {
        Interlocked.Increment(ref _loadVersion);
        _latest.Cancel();
        foreach (var step in Steps) step.ReleaseImage();
    }
}

/// <summary>
/// Gives the typeset formula the Symbol field of each input and suite constant of a resolved suite test. It matches the symbols the
/// test designer's preview uses (the designer keeps its own private copy).
/// </summary>
internal sealed class SuiteTestSymbols : IFormulaSymbols
{
    private readonly IReadOnlyList<SuiteInput> _inputs;
    private readonly IReadOnlyList<SuiteConstant> _constants;

    public SuiteTestSymbols(IReadOnlyList<SuiteInput> inputs, IReadOnlyList<SuiteConstant> constants)
    {
        _inputs = inputs;
        _constants = constants;
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <inheritdoc />
    public string? SymbolFor(ReferencePath path) => path.Kind switch
    {
        VariableKind.Input => Blank(_inputs.FirstOrDefault(i => i.Id == path.Id)?.Symbol),
        VariableKind.Const => Blank(_constants.FirstOrDefault(c => c.Id == path.Id)?.Symbol),
        _ => null
    };

    /// <inheritdoc />
    public string? ValueTextFor(ReferencePath path) => path.Kind switch
    {
        VariableKind.Input => _inputs.FirstOrDefault(i => i.Id == path.Id)?.Nominal?.ToString("R", CultureInfo.InvariantCulture),
        VariableKind.Const => _constants.FirstOrDefault(c => c.Id == path.Id)?.Value.ToString("R", CultureInfo.InvariantCulture),
        _ => null
    };
}

/// <summary>An instrument in the testing dialog's Test Equipment tab (ticked when it was used).</summary>
public sealed partial class InstrumentChoiceViewModel : ObservableObject
{
    private readonly TestSessionEditorViewModel _owner;

    /// <summary>The current instrument (null when it has since been deleted).</summary>
    private readonly TestInstrument? _instrument;

    /// <summary>What this session recorded when it was saved (kept so later recalibrations don't change it).</summary>
    private readonly SessionInstrument? _recorded;

    private readonly bool _keepRecorded;

    public InstrumentChoiceViewModel(TestSessionEditorViewModel owner, TestInstrument? instrument, SessionInstrument? recorded,
        DateTime testDate, bool keepRecorded)
    {
        _owner = owner;
        _instrument = instrument;
        _recorded = recorded;
        _keepRecorded = keepRecorded || instrument is null;
        _isSelected = recorded is not null;
        Evaluate(testDate);
    }

    private SessionInstrument Snapshot =>
        _recorded is not null && _keepRecorded ? _recorded : _instrument?.ToSessionInstrument() ?? _recorded!;

    public int InstrumentId => Snapshot.InstrumentId;
    public string Name => Snapshot.Name;
    public string Detail => string.Join(" · ", new[]
    {
        _instrument?.Category, Snapshot.MakeModel,
        string.IsNullOrWhiteSpace(Snapshot.SerialNumber) ? null : $"S/N {Snapshot.SerialNumber}",
        _instrument is null ? "no longer in the equipment list" : _instrument.IsRetired ? "retired" : null
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanSelect))]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _owner.InstrumentsChanged();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanSelect), nameof(IsPending))]
    private bool _isExpired;

    /// <summary>Calibration due within <see cref="TestInstrument.DueSoonDays"/> days of the test date.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPending))]
    private bool _isDueSoon;

    /// <summary>Calibration valid on the test date and not due soon.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPending))]
    private bool _isCurrent;

    /// <summary>No calibration due date recorded (shown neutral).</summary>
    public bool IsPending => !IsExpired && !IsDueSoon && !IsCurrent;

    [ObservableProperty] private string _statusText = string.Empty;

    /// <summary>An instrument whose calibration had run out by the test date can't be chosen (it can be unticked).</summary>
    public bool CanSelect => _owner.CanEdit && (IsSelected || !IsExpired);

    /// <summary>Re-checks the calibration against the test date.</summary>
    internal void Evaluate(DateTime testDate)
    {
        var due = Snapshot.CalibrationDue;
        var state = TestInstrument.StateOf(due, testDate);
        IsExpired = state == CalibrationState.Expired;
        IsDueSoon = state == CalibrationState.DueSoon;
        IsCurrent = state == CalibrationState.Current;
        StatusText = TestInstrument.StateText(state, due, testDate) + (IsExpired ? " (before the test date)" : "");
    }

    public SessionInstrument ToSessionInstrument() => Snapshot;
}
