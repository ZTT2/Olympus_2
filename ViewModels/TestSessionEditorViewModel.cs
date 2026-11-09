using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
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

        // If Olympus hits an unexpected error while this dialog is open, the readings are saved as a draft.
        if (!IsReadOnly) CrashHandler.RegisterDraftSaver(this, SaveDraftAfterError);
    }

    public Sites Site { get; }
    public Units Unit { get; }
    public TestProtocol Protocol { get; }
    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;
    public bool IsNew => _existing is null;

    public string Title => IsReadOnly ? "Test Results"
        : IsRetest ? (IsNew ? "Retest of Failed Items" : "Edit Retest")
        : IsSigned ? "Amend Signed Test"
        : IsNew ? "New Test" : "Edit Test";

    // ------------------------------------------------------------------ signing, amendments and retests

    private readonly int? _retestOfSessionId;

    /// <summary>True when this test re-measures only the failed items of an earlier one.</summary>
    public bool IsRetest => _retestOfSessionId is not null;

    public string RetestText => "Retest: only the items that failed are listed. Completing it links the result to the original test's follow-ups.";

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
            if (!byId.TryGetValue(entry.Definition.Id, out var last)) continue;
            filled += entry.FillFrom(last);
        }

        var used = _previous.Instruments.Select(i => i.InstrumentId).ToHashSet();
        foreach (var instrument in Instruments.Where(i => !i.IsSelected && !i.IsExpired && used.Contains(i.InstrumentId)))
            instrument.IsSelected = true;

        InfoMessage = filled == 0
            ? "Every field already has a value: nothing was copied."
            : $"Copied {filled} reading{(filled == 1 ? "" : "s")} from the {_previous.TestDateDisplay} test. Check each one before completing.";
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

            input.Value = value.ToString(CultureInfo.CurrentCulture);
            filled++;
        }

        return (filled, unmatched);
    }

    // ------------------------------------------------------------------ keyboard entry

    /// <summary>
    /// The reading after this one, in the order they are shown, skipping tests marked Not performed. Null after the
    /// last reading. Enter in a reading moves here.
    /// </summary>
    public TestInputViewModel? NextInput(TestInputViewModel current)
    {
        var all = Tests.Where(t => !t.NotPerformed).SelectMany(t => t.Inputs).ToList();
        var index = all.IndexOf(current);
        return index >= 0 && index + 1 < all.Count ? all[index + 1] : null;
    }

    /// <summary>The first reading still to enter (where the cursor starts), or null when every reading has a value.</summary>
    public TestInputViewModel? FirstEmptyInput() =>
        Tests.Where(t => !t.NotPerformed).SelectMany(t => t.Inputs).FirstOrDefault(i => string.IsNullOrWhiteSpace(i.Value));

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

    public DateTime? TestDate =>
        DateTime.TryParseExact(TestDateText?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ||
        DateTime.TryParse(TestDateText?.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.None, out d)
            ? d.Date
            : null;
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
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(OverallIsPass), nameof(OverallIsFail), nameof(OverallIsIncomplete))]
    private string _overallResult = TestStatus.Incomplete;

    public bool OverallIsPass => OverallResult == TestStatus.Pass;
    public bool OverallIsFail => OverallResult == TestStatus.Fail;
    public bool OverallIsIncomplete => !OverallIsPass && !OverallIsFail;

    public string ProgressText => $"{Tests.Count - IncompleteCount} of {Tests.Count} tests done";

    internal void UpdateSummary()
    {
        PassCount = Tests.Count(t => t.Status == TestStatus.Pass);
        FailCount = Tests.Count(t => t.Status == TestStatus.Fail);
        IncompleteCount = Tests.Count(t => t.Status == TestStatus.Incomplete);
        NotPerformedCount = Tests.Count(t => t.Status == TestStatus.NotPerformed);
        OverallResult = TestStatus.Overall(Tests.Select(t => t.Status));
        OnPropertyChanged(nameof(ProgressText));
    }

    // ------------------------------------------------------------------ navigation

    /// <summary>Raised to ask the view to scroll a tab to an entry (the tab and the entry's index).</summary>
    public event Action<int, int>? ScrollRequested;

    internal void ShowWalkthrough(int index)
    {
        SelectedTabIndex = WalkthroughTab;
        ScrollRequested?.Invoke(WalkthroughTab, index);
    }

    internal void ShowTest(int index)
    {
        SelectedTabIndex = TestsTab;
        ScrollRequested?.Invoke(TestsTab, index);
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
            CreatedDate = _existing?.CreatedDate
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

    [RelayCommand]
    private void Complete() => Save(TestSession.Complete);

    private void Save(string status)
    {
        if (!Persist(status)) return;
        CrashHandler.UnregisterDraftSaver(this);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>Validates and stores the session without closing the dialog; false (with a message) when it can't be saved.</summary>
    private bool Persist(string status)
    {
        if (IsReadOnly) return false;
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
            TestManager.SaveSession(session);
            _sessionId = session.Id;
            if (session.RetestOfSessionId is { } original && session.IsComplete)
                TestIssues.LinkRetest(original, session.Id!.Value);
            Result = session;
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
        if (IsReadOnly || Unit.id is null || _existing is { IsComplete: true } || IsSigned) return null;
        var session = BuildSession(TestSession.Draft);
        TestManager.SaveSession(session);
        _sessionId = session.Id;
        return $"{ExportService.UnitLabel(Unit)}, {session.TestDateDisplay}";
    }

    [RelayCommand]
    private async Task ExportPdf(Control? anchor)
    {
        try
        {
            var session = BuildSession(_existing?.Status ?? TestSession.Draft);
            var data = new TestReportData(Site, Unit, session, Protocol);
            var saved = await ExportService.SaveAsync(anchor, "Export test report",
                TestReportService.DefaultFileName(Site, Unit, session), ExportService.PdfFile,
                async () =>
                {
                    var withImages = _sessionId is { } id ? data with { Images = await ReportImages.ForSessionAsync(id, default) } : data;
                    return await Task.Run(() => TestReportService.GeneratePdf(withImages with { Letterhead = PracticeBrandManager.LoadLetterhead() }));
                });
            if (saved is not null) ValidationMessage = $"Report saved: {saved}";
        }
        catch (Exception e)
        {
            ValidationMessage = $"Could not create the report: {e.Message}";
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        CrashHandler.UnregisterDraftSaver(this);
        _dialog.Close(this);
    }
}

/// <summary>One test in the testing dialog: its inputs, live result and notes.</summary>
public partial class TestEntryViewModel : ObservableObject
{
    private readonly TestSessionEditorViewModel _owner;

    public TestEntryViewModel(TestSessionEditorViewModel owner, TestDefinition definition, int index, TestResult? stored,
        bool isFirstInSection, TestResult? previous = null)
    {
        _owner = owner;
        Definition = definition;
        Index = index;
        IsFirstInSection = isFirstInSection;
        _notes = stored?.Notes;
        _notPerformed = stored?.Status == TestStatus.NotPerformed;
        PreviousValue = previous?.ResultValue;
        PreviousStatus = previous?.Status;

        var values = stored?.Inputs ?? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var first = true;
        foreach (var input in definition.Inputs)
        {
            Inputs.Add(new TestInputViewModel(this, definition, input, values, first));
            first = false;
        }

        Evaluate();
    }

    /// <summary>This test's result at the previous completed test (null when there was none or it had no value).</summary>
    public double? PreviousValue { get; }

    public string? PreviousStatus { get; }

    public bool HasPrevious => PreviousValue is not null || PreviousStatus is not null;

    public string PreviousText => PreviousValue is { } v
        ? $"Previous: {Definition.FormatResult(v)} {Definition.ResultUnit}".Trim()
        : PreviousStatus is { } st ? $"Previous: {st}" : string.Empty;

    /// <summary>
    /// The result moved more than 10 % from the previous test. Still judged against the limits: this only asks for a
    /// second look, because a large change within limits is often drift, a set-up difference or a typo.
    /// </summary>
    public bool IsSharpChange => !IsChecklist && TestSessionFactory.IsSharpChange(PreviousValue, Evaluation.Value);

    public string ChangeText => IsSharpChange && PreviousValue is { } p && Evaluation.Value is { } v && Math.Abs(p) > double.Epsilon
        ? $"Changed {(v - p) / Math.Abs(p):+0%;-0%} since the previous test: check the set-up and the reading"
        : string.Empty;

    /// <summary>Copies the stored readings of an earlier result into the fields that are still empty. Returns how many were filled.</summary>
    internal int FillFrom(TestResult earlier)
    {
        var filled = 0;
        foreach (var input in Inputs)
        {
            if (!string.IsNullOrWhiteSpace(input.Value)) continue;
            if (!earlier.Inputs.TryGetValue(input.Input.Id, out var value) || string.IsNullOrWhiteSpace(value)) continue;
            input.Value = value;
            filled++;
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
    public string LimitText => Definition.LimitText;
    public bool IsChecklist => Definition.IsChecklist;
    public bool HasTargets => Definition.HasTargets;
    public bool CanEdit => _owner.CanEdit;
    public bool IsReadOnly => _owner.IsReadOnly;

    public ObservableCollection<TestInputViewModel> Inputs { get; } = new();

    [ObservableProperty] private string? _notes;
    [ObservableProperty] private bool _notPerformed;

    partial void OnNotPerformedChanged(bool value) => Evaluate();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(ResultText), nameof(Detail), nameof(HasDetail), nameof(IsPass),
        nameof(IsFail), nameof(IsPending), nameof(IsSharpChange), nameof(ChangeText))]
    private TestEvaluation _evaluation = new(null, TestStatus.Incomplete, string.Empty);

    public string Status => Evaluation.Status;
    public bool IsPass => Status == TestStatus.Pass;
    public bool IsFail => Status == TestStatus.Fail;
    public bool IsPending => !IsPass && !IsFail;

    public string ResultText => Evaluation.Value is { } v
        ? $"{Definition.FormatResult(v)} {Definition.ResultUnit}".Trim()
        : IsChecklist ? Evaluation.Detail : "—";

    public string Detail => IsChecklist ? string.Empty : Evaluation.Detail;
    public bool HasDetail => Detail.Length > 0;

    internal void Evaluate()
    {
        Evaluation = TestEvaluator.Evaluate(Definition, Values(), NotPerformed);
        _owner.UpdateSummary();
    }

    private Dictionary<string, string?> Values()
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in Inputs) input.WriteTo(values);
        return values;
    }

    [RelayCommand]
    private void ShowWalkthrough() => _owner.ShowWalkthrough(Index);

    public TestResult ToResult()
    {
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

/// <summary>One reading (or checklist item) of a test.</summary>
public partial class TestInputViewModel : ObservableObject
{
    private readonly TestEntryViewModel _entry;

    public TestInputViewModel(TestEntryViewModel entry, TestDefinition test, TestInput input,
        IReadOnlyDictionary<string, string?> stored, bool isFirst = false)
    {
        _entry = entry;
        IsFirst = isFirst;
        Input = input;
        IsChecklist = test.IsChecklist;
        HasTarget = test.HasTargets;
        _value = stored.TryGetValue(input.Id, out var v) ? v : null;
        _target = stored.TryGetValue(TestEvaluator.TargetKey(input.Id), out var t) && !string.IsNullOrWhiteSpace(t)
            ? t
            : input.Nominal?.ToString(CultureInfo.CurrentCulture);
    }

    public TestInput Input { get; }

    /// <summary>The test this reading belongs to (its live result and limits are shown beside the first reading).</summary>
    public TestEntryViewModel Entry => _entry;

    /// <summary>The first reading of its test: the result, limits and previous value are shown on this row.</summary>
    public bool IsFirst { get; }

    public string Label => Input.Label;
    public string? Unit => Input.Unit;
    public bool IsChecklist { get; }
    public bool IsNumeric => !IsChecklist;
    public bool HasTarget { get; }
    public bool CanEdit => _entry.CanEdit;
    public bool IsReadOnly => _entry.IsReadOnly;
    public IReadOnlyList<string> Choices => TestStatus.ItemChoices;

    public string ValuePlaceholder => Input.Nominal is { } n && !HasTarget
        ? $"e.g. {n.ToString(CultureInfo.CurrentCulture)}"
        : "Reading";

    /// <summary>The reading (numeric tests) or Pass / Fail / N/A (checklists).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsInvalid))]
    private string? _value;

    /// <summary>The target to compare with (pre-filled from the protocol; can be changed).</summary>
    [ObservableProperty] private string? _target;

    /// <summary>True when something that isn't a number was typed.</summary>
    public bool IsInvalid => IsNumeric && !string.IsNullOrWhiteSpace(Value) && !TestFormat.TryParse(Value, out _);

    partial void OnValueChanged(string? value) => _entry.Evaluate();
    partial void OnTargetChanged(string? value) => _entry.Evaluate();

    internal void WriteTo(Dictionary<string, string?> values)
    {
        if (!string.IsNullOrWhiteSpace(Value)) values[Input.Id] = Value.Trim();
        if (!HasTarget || string.IsNullOrWhiteSpace(Target)) return;
        // Only store a target that differs from the protocol's, so protocol corrections still apply.
        if (Input.Nominal is { } nominal && TestFormat.TryParse(Target, out var t) && Math.Abs(t - nominal) < 1e-12) return;
        values[TestEvaluator.TargetKey(Input.Id)] = Target.Trim();
    }
}

/// <summary>The walkthrough for one test, with the notes for this unit's make and model.</summary>
public sealed partial class WalkthroughEntryViewModel : ObservableObject
{
    private readonly TestSessionEditorViewModel _owner;

    public WalkthroughEntryViewModel(TestSessionEditorViewModel owner, TestEntryViewModel test, Units unit)
    {
        _owner = owner;
        Test = test;
        var w = test.Definition.Walkthrough;
        Steps = w.Steps.Select((s, i) => $"{i + 1}. {s}").ToList();
        UnitNotes = w.ManufacturerNotes.Where(n => n.AppliesTo(unit.Make, unit.Model))
            .Select(n => $"{n.Heading}: {n.Note}").ToList();
        OtherNotes = w.ManufacturerNotes.Where(n => !n.AppliesTo(unit.Make, unit.Model))
            .Select(n => $"{n.Heading}: {n.Note}").ToList();
        UnitNotesHeader = $"FOR THIS UNIT ({ExportService.UnitLabel(unit).ToUpperInvariant()})";
    }

    public TestEntryViewModel Test { get; }
    public string Number => Test.Number;
    public string Name => Test.Name;
    public bool IsFirstInSection => Test.IsFirstInSection;
    public string SectionHeader => Test.SectionHeader;
    public string? Purpose => Test.Definition.Walkthrough.Purpose;
    public bool HasPurpose => !string.IsNullOrWhiteSpace(Purpose);
    public IReadOnlyList<string> Equipment => Test.Definition.Walkthrough.Equipment;
    public bool HasEquipment => Equipment.Count > 0;
    public string EquipmentText => string.Join(" · ", Equipment);
    public IReadOnlyList<string> Steps { get; }
    public bool HasSteps => Steps.Count > 0;
    public IReadOnlyList<string> Notes => Test.Definition.Walkthrough.Notes;
    public bool HasNotes => Notes.Count > 0;
    public string UnitNotesHeader { get; }
    public IReadOnlyList<string> UnitNotes { get; }
    public bool HasUnitNotes => UnitNotes.Count > 0;
    public IReadOnlyList<string> OtherNotes { get; }
    public bool HasOtherNotes => OtherNotes.Count > 0;
    public string CriteriaText => $"Pass criteria: {Test.Criteria ?? Test.LimitText}";
    public string? Reference => Test.Reference;
    public bool HasReference => Test.HasReference;

    [RelayCommand]
    private void BackToTest() => _owner.ShowTest(Test.Index);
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
