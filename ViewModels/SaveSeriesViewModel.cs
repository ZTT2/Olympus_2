using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Pre-fills and locks the unit, test session and kind (testing dialog, Daily QC, a unit's Images tab).</summary>
public sealed record SaveSeriesContext(int UnitId, int? TestSessionId, string? Kind, int? QcRecordId = null);

/// <summary>One imported series in the save dialog.</summary>
public sealed partial class SaveSeriesRow : ObservableObject
{
    public SaveSeriesRow(ImportedSeries series, bool include)
    {
        Series = series;
        _include = include;
        Title = $"{series.Modality} · {series.Description}";
        Detail = series.FrameCount.Plural("image");
        NeedsBlackout = series.Slices.Any(DicomBlackout.RequiresBlackout);
        // The scan setting is stored and audited: never pre-fill it with header text that names the patient.
        _scanSetting = DicomAnonymiser.ContainsPatientText(series.Description, series.PatientName, series.Slices.FirstOrDefault()?.PatientId)
            ? string.Empty
            : series.Description;
    }

    public ImportedSeries Series { get; }
    public string Title { get; }
    public string Detail { get; }

    /// <summary>Burned-in text is possible (glossary: black-out): the series can't be saved until it is blacked out.</summary>
    public bool NeedsBlackout { get; }

    [ObservableProperty] private bool _include;
    [ObservableProperty] private string _scanSetting;
    [ObservableProperty] private bool _markBaseline;
    [ObservableProperty] private string _replacesBaselineText = string.Empty;
    [ObservableProperty] private string _status = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BlackoutDone), nameof(BlackoutText))]
    private BlackoutPlan? _blackout;

    public bool BlackoutDone => Blackout is not null;

    public string BlackoutText => !NeedsBlackout && Blackout is null ? string.Empty
        : Blackout is null ? "Black-out required" : "Blacked out";
}

/// <summary>A protocol test that a test series can be linked to.</summary>
public sealed partial class SelectableTest(string id, string name) : ObservableObject
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>A test session in the save dialog's list (Id null = none).</summary>
public sealed record SessionOption(int? Id, string Text, bool IsSigned, string? UnitType);

/// <summary>A follow-up an artifact record can be linked to (Id null = none).</summary>
public sealed record IssueOption(int? Id, string Text);

/// <summary>
/// The *Save to unit…* (DICOM Viewer) and *Add image series…* (testing dialog, Images tab) dialog: choose the unit,
/// the series kind, a scan setting per series, baselines and links, review the anonymisation, then save each
/// ticked series through <see cref="SeriesSaver"/>. Nothing is saved until every check passes.
/// </summary>
public sealed partial class SaveSeriesViewModel : ViewModelBase
{
    public const string WaterScanSetting = SaveSeriesSuggestion.WaterScanSetting;

    private static readonly SessionOption NoSession = new(null, "None", false, null);
    private static readonly IssueOption NoIssue = new(null, "None");

    private readonly DialogManager _dialog;
    private readonly List<Units> _allUnits;
    private readonly SaveSeriesContext? _context;
    private CancellationTokenSource? _saveCts;

    public SaveSeriesViewModel(DialogManager dialog, IReadOnlyList<ImportedSeries> series, SaveSeriesContext? context = null, ImportedSeries? chosen = null)
    {
        _dialog = dialog;
        _context = context;
        InnerDialog.Register<BlackoutEditorView, BlackoutEditorViewModel>();
        _blackoutEditor = OpenBlackoutEditor;
        ConfirmWrongUnit = AskWrongUnit;
        foreach (var s in series)
        {
            var row = new SaveSeriesRow(s, chosen is null || ReferenceEquals(s, chosen));
            row.PropertyChanged += OnRowChanged;
            Rows.Add(row);
        }

        _allUnits = EquipmentManager.GetUnits();
        Sites = EquipmentManager.GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        Units? unit = null;
        if (context is not null)
        {
            unit = _allUnits.FirstOrDefault(u => u.id == context.UnitId);
            IsContextLocked = unit is not null;   // a unit deleted while the page was open leaves the choice open (A18-25)
            _isTestSeries = context.Kind != SeriesKinds.Artifact;
        }
        else if (series.FirstOrDefault()?.Slices.FirstOrDefault() is { } first)
        {
            unit = MatchUnit(first);
        }
        if (unit is not null)
        {
            SelectedSite = Sites.FirstOrDefault(s => s.SiteID == unit.SiteID);
            SelectedUnit = Units.FirstOrDefault(u => u.id == unit.id);
        }
        if (context?.TestSessionId is { } sessionId) SelectedSession = Sessions.FirstOrDefault(s => s.Id == sessionId) ?? SelectedSession;
        UpdatePreview();
    }

    private static SessionOption SessionOptionFor(TestSession s) =>
        new(s.Id, $"{s.TestDateDisplay} · {s.TestType} · {(s.IsSigned ? "Signed" : s.Status)}", s.IsSigned, s.UnitType);

    public string DialogTitle => _context is null ? "Save to unit" : "Add image series";

    public string Subtitle =>
        "Each series is anonymised before it is saved: patient details, institution and private tags are removed (except the " +
        "scanner's reconstruction method and strength); dates, technique and device are kept. Imported files are not changed.";

    public ObservableCollection<SaveSeriesRow> Rows { get; } = new();
    public IReadOnlyList<Sites> Sites { get; }
    public ObservableCollection<Units> Units { get; } = new();
    public ObservableCollection<string> ScanSettingOptions { get; } = new();
    public ObservableCollection<SessionOption> Sessions { get; } = new() { NoSession };
    public ObservableCollection<SelectableTest> Tests { get; } = new();
    public ObservableCollection<IssueOption> Issues { get; } = new() { NoIssue };

    /// <summary>Unit, session and kind came from where the dialog was opened and can't be changed (not when that unit no longer exists).</summary>
    public bool IsContextLocked { get; }

    public bool CanChooseUnit => !IsContextLocked;

    /// <summary>A context without a kind (the unit's Images tab) locks only the unit.</summary>
    public bool CanChooseKind => !IsContextLocked || _context?.Kind is null;

    public bool CanChooseSession => !IsContextLocked || (_context?.Kind is null && _context?.TestSessionId is null);

    [ObservableProperty] private Sites? _selectedSite;
    [ObservableProperty] private Units? _selectedUnit;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsArtifactRecord))]
    private bool _isTestSeries = true;

    [ObservableProperty] private bool _isPhantomConfirmed;
    [ObservableProperty] private string? _description;
    [ObservableProperty] private string? _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAmendmentReason))]
    private SessionOption? _selectedSession = NoSession;

    [ObservableProperty] private IssueOption? _selectedIssue = NoIssue;
    [ObservableProperty] private string? _amendmentReason;

    /// <summary>The message under the description box; set when Save finds it empty, cleared when it changes.</summary>
    [ObservableProperty] private string? _descriptionError;

    /// <summary>The message under the amendment reason box; set when Save finds it empty, cleared when it changes.</summary>
    [ObservableProperty] private string? _amendmentReasonError;

    partial void OnDescriptionChanged(string? value) => DescriptionError = null;

    partial void OnAmendmentReasonChanged(string? value) => AmendmentReasonError = null;

    private const string DescriptionMessage = "Describe the artifact or image quality problem.";
    private const string AmendmentReasonMessage = "Enter an amendment reason: this test is signed.";
    [ObservableProperty] private string _previewText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    private bool _isSaving;

    [ObservableProperty] private int _progress;
    [ObservableProperty] private int _progressMaximum = 1;

    /// <summary>The other kind; the two are radio buttons.</summary>
    public bool IsArtifactRecord
    {
        get => !IsTestSeries;
        set => IsTestSeries = !value;
    }

    public string Kind => IsTestSeries ? SeriesKinds.Test : SeriesKinds.Artifact;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);
    public bool CanSave => !IsSaving;
    public bool ShowAmendmentReason => IsTestSeries && SelectedSession?.IsSigned == true;
    public bool HasTests => Tests.Count > 0;

    /// <summary>
    /// Opens the black-out editor for a row and returns its plan (null when cancelled). Set by the page that opens the
    /// dialog; the black-out button is hidden while there is no editor.
    /// </summary>
    public Func<SaveSeriesRow, Task<BlackoutPlan?>>? BlackoutEditor
    {
        get => _blackoutEditor;
        set { _blackoutEditor = value; OnPropertyChanged(nameof(CanBlackOut)); }
    }

    private Func<SaveSeriesRow, Task<BlackoutPlan?>>? _blackoutEditor;

    public bool CanBlackOut => BlackoutEditor is not null;

    /// <summary>Dialogs opened over this one (the black-out editor).</summary>
    public DialogManager InnerDialog { get; } = new();

    /// <summary>The default <see cref="BlackoutEditor"/>: the black-out editor over this dialog.</summary>
    private Task<BlackoutPlan?> OpenBlackoutEditor(SaveSeriesRow row)
    {
        var done = new TaskCompletionSource<BlackoutPlan?>();
        var editor = new BlackoutEditorViewModel(InnerDialog, row.Series);
        InnerDialog.CreateDialog(editor)
            .WithSuccessCallback(_ => { done.TrySetResult(editor.Result); editor.Dispose(); })
            .WithCancelCallback(() => { done.TrySetResult(null); editor.Dispose(); })
            .Show();
        return done.Task;
    }

    /// <summary>The ids of the series saved.</summary>
    public IReadOnlyList<int> Result { get; private set; } = Array.Empty<int>();

    private bool _askingWrongUnit;

    /// <summary>
    /// Asks the wrong-unit question (<see cref="SeriesUnitCheck"/>) and returns true for Save anyway. By default a dialog over
    /// this one (Save anyway / Cancel); tests replace it.
    /// </summary>
    public Func<string, Task<bool>> ConfirmWrongUnit { get; set; }

    /// <summary>The wrong-unit question for the ticked series (each different one once), or null when they may all be from the unit.</summary>
    internal static string? WrongUnitWarning(Units unit, IEnumerable<SaveSeriesRow> included)
    {
        var warnings = included
            .Select(r => r.Series.Slices.FirstOrDefault())
            .OfType<DicomHeader>()
            .Select(h => SeriesUnitCheck.Warning(h.DeviceSerial, h.StationName, h.Manufacturer, h.Model, unit))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return warnings.Count == 0 ? null : string.Join(Environment.NewLine, warnings);
    }

    /// <summary>The default <see cref="ConfirmWrongUnit"/>: Save anyway / Cancel over this dialog.</summary>
    private Task<bool> AskWrongUnit(string warning)
    {
        var done = new TaskCompletionSource<bool>();
        InnerDialog.CreateDialog("Different unit?", warning)
            .WithPrimaryButton("Save anyway", () =>
            {
                InnerDialog.Close(true);
                done.TrySetResult(true);
            })
            .WithCancelButton("Cancel", () =>
            {
                InnerDialog.Close(false);
                done.TrySetResult(false);
            })
            .Show();
        return done.Task;
    }

    // ------------------------------------------------------------------ choices

    /// <summary>A unit whose serial matches the Device Serial Number, then one whose serial or room matches the Station Name (<see cref="SeriesUnitCheck.BestMatch"/>).</summary>
    private Units? MatchUnit(DicomHeader h) => SeriesUnitCheck.BestMatch(h.DeviceSerial, h.StationName, _allUnits);

    partial void OnSelectedSiteChanged(Sites? value)
    {
        Units.Clear();
        foreach (var u in _allUnits.Where(u => value is not null && u.SiteID == value.SiteID)
                     .OrderBy(u => u.Modality).ThenBy(u => u.Make).ThenBy(u => u.SerialNumber))
            Units.Add(u);
        if (SelectedUnit is not null && !Units.Contains(SelectedUnit)) SelectedUnit = null;
    }

    partial void OnSelectedUnitChanged(Units? value)
    {
        ScanSettingOptions.Clear();
        Sessions.Clear();
        Sessions.Add(NoSession);
        Issues.Clear();
        Issues.Add(NoIssue);
        if (value?.id is { } unitId)
        {
            var options = new List<string>();
            if (string.Equals(value.Modality, Modalities.CT, StringComparison.OrdinalIgnoreCase))
            {
                options.AddRange(CtProtocols.All.Select(p => "ACR – " + p.Name));
                options.Add(WaterScanSetting);
            }
            options.AddRange(ImageSeriesManager.ForUnit(unitId).Select(s => s.ScanSetting));
            foreach (var o in options.Where(o => !string.IsNullOrWhiteSpace(o)).Distinct(StringComparer.OrdinalIgnoreCase)) ScanSettingOptions.Add(o);

            var sessions = TestManager.GetSessions(unitId).Where(s => !s.IsImported).ToList();   // an imported test takes no images (Q37)
            foreach (var s in sessions.Where(s => s.Status == TestSession.Draft).Concat(sessions.Where(s => s.Status != TestSession.Draft).Take(10)))
                Sessions.Add(SessionOptionFor(s));
            // The testing dialog's own test is always offered, however old (it is locked when the dialog opens from it).
            if (_context?.TestSessionId is { } contextSession && Sessions.All(o => o.Id != contextSession)
                && sessions.FirstOrDefault(s => s.Id == contextSession) is { } own)
                Sessions.Add(SessionOptionFor(own));

            foreach (var issue in TestIssues.Get(unitId).Where(i => i.IsOpen))
                Issues.Add(new IssueOption(issue.Id, $"{issue.TestName} · opened {issue.OpenedDate.ToIsoDay()}"));
        }
        SelectedSession = NoSession;
        SelectedIssue = NoIssue;
        foreach (var row in Rows) UpdateBaselineText(row);
        UpdateSuggestion();
    }

    partial void OnSelectedSessionChanged(SessionOption? value)
    {
        Tests.Clear();
        if (value?.Id is { } sessionId)
        {
            // The session's stamped suite version first (falls back to the legacy protocol inside).
            var protocol = TestManager.GetSession(sessionId) is { } session
                ? TestReportService.ProtocolFor(session)
                : TestProtocolService.For(value.UnitType ?? SelectedUnit?.Modality);
            if (protocol is not null)
                foreach (var test in protocol.Tests) Tests.Add(new SelectableTest(test.Id, test.Name));
        }
        OnPropertyChanged(nameof(HasTests));
    }

    partial void OnIsTestSeriesChanged(bool value)
    {
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(ShowAmendmentReason));
        UpdatePreview();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not SaveSeriesRow row) return;
        if (e.PropertyName is nameof(SaveSeriesRow.ScanSetting) or nameof(SaveSeriesRow.MarkBaseline)) UpdateBaselineText(row);
        if (e.PropertyName is nameof(SaveSeriesRow.Include))
        {
            UpdatePreview();
            if (row.Include) ShowSeries?.Invoke(row.Series);
        }
    }

    private void UpdateBaselineText(SaveSeriesRow row)
    {
        if (!row.MarkBaseline || SelectedUnit?.id is not { } unitId || string.IsNullOrWhiteSpace(row.ScanSetting))
        {
            row.ReplacesBaselineText = string.Empty;
            return;
        }
        row.ReplacesBaselineText = ImageSeriesManager.BaselineFor(unitId, row.ScanSetting.Trim()) is { } current
            ? $"Replaces the baseline of {(current.BaselineSince ?? current.CreatedAt).ToString("d MMM yyyy", CultureInfo.CurrentCulture)}"
            : "First baseline for this scan setting";
    }

    /// <summary>The anonymisation preview of the first ticked series' first file.</summary>
    private void UpdatePreview()
    {
        var row = Rows.FirstOrDefault(r => r.Include) ?? Rows.FirstOrDefault();
        if (row?.Series.Slices.FirstOrDefault() is not { } header) { PreviewText = string.Empty; return; }
        try
        {
            var sample = DicomFile.Open(header.FilePath, FileReadOption.SkipLargeTags).Dataset;
            var preview = new DicomAnonymiser(IsTestSeries ? DicomAnonymiser.TestSeriesName : DicomAnonymiser.ArtifactName).Preview(sample);
            var lines = preview.Changes
                .GroupBy(c => c.Action.StartsWith("Replaced", StringComparison.Ordinal) ? "Replaced" : c.Action)
                .OrderBy(g => g.Key switch { "Removed" => 0, "Replaced" => 1, "New UID" => 2, _ => 3 })
                .Select(g => $"{(g.Key == "New UID" ? "New UIDs" : g.Key)}: {string.Join(", ", g.Select(c => c.Action.StartsWith("Replaced with", StringComparison.Ordinal) ? $"{c.Field} ({c.Action[9..]})" : c.Field).Distinct())}")
                .ToList();
            if (preview.LeftoverHits.Count > 0)
                lines.Add("Patient text found and removed: " + string.Join(", ", preview.LeftoverHits));
            PreviewText = string.Join(Environment.NewLine, lines);
        }
        catch (Exception e) when (e is DicomException or IOException or UnauthorizedAccessException)
        {
            PreviewText = "The preview could not be read: " + e.Message;
        }
    }

    // ------------------------------------------------------------------ commands

    [RelayCommand]
    private async Task BlackOut(SaveSeriesRow? row)
    {
        if (row is null || BlackoutEditor is not { } editor) return;
        if (await editor(row) is { } plan) row.Blackout = plan;
    }

    /// <summary>The first problem that stops the save, or null.</summary>
    private string? Problem(IReadOnlyList<SaveSeriesRow> included)
    {
        if (SelectedUnit?.id is null) return "Choose a unit.";
        if (included.Count == 0) return "Tick at least one series to save.";
        if (IsTestSeries && !IsPhantomConfirmed) return "Tick “This is a phantom / QA acquisition” to save a test series.";
        if (IsArtifactRecord && string.IsNullOrWhiteSpace(Description)) return DescriptionMessage;
        if (included.FirstOrDefault(r => string.IsNullOrWhiteSpace(r.ScanSetting)) is { } blank) return $"Enter a scan setting for {blank.Title}.";
        if (included.FirstOrDefault(r => r.NeedsBlackout && r.Blackout is null) is { } burned) return $"Black out burned-in text first: {burned.Title}.";
        if (ShowAmendmentReason && string.IsNullOrWhiteSpace(AmendmentReason)) return AmendmentReasonMessage;
        return null;
    }

    [RelayCommand]
    private async Task Save()
    {
        ValidationMessage = DescriptionError = AmendmentReasonError = null;
        if (IsSaving) return;
        var included = Rows.Where(r => r.Include).ToList();
        if (Problem(included) is { } problem)
        {
            ValidationMessage = problem;
            if (problem == DescriptionMessage) DescriptionError = problem;
            if (problem == AmendmentReasonMessage) AmendmentReasonError = problem;
            return;
        }

        if (WrongUnitWarning(SelectedUnit!, included) is { } warning)
        {
            if (_askingWrongUnit) return;   // no second question while one is open
            _askingWrongUnit = true;
            bool confirmed;
            try { confirmed = await ConfirmWrongUnit(warning); }
            finally { _askingWrongUnit = false; }
            if (!confirmed || IsSaving) return;
        }

        var unitId = SelectedUnit!.id!.Value;
        var sessionId = IsTestSeries ? SelectedSession?.Id : null;
        if (await RecycleStop(included, unitId, sessionId) is { } recycled)
        {
            ValidationMessage = recycled;
            return;
        }
        var tests = sessionId is null ? Array.Empty<string>() : Tests.Where(t => t.IsSelected).Select(t => t.Id).ToArray();
        var issueId = IsArtifactRecord ? SelectedIssue?.Id : null;
        var reason = ShowAmendmentReason ? AmendmentReason?.Trim() : null;
        var saved = new List<int>(Result);
        var cts = new CancellationTokenSource();
        _saveCts = cts;
        IsSaving = true;
        Progress = 0;
        ProgressMaximum = Math.Max(1, included.Sum(r => r.Series.Slices.Count));
        var before = 0;
        try
        {
            foreach (var row in included)
            {
                row.Status = "Saving…";
                var offset = before;
                var progress = new Progress<int>(n => Progress = offset + n);
                try
                {
                    var result = await SeriesSaver.SaveAsync(new SaveSeriesRequest(row.Series, unitId, Kind, row.ScanSetting.Trim(), row.MarkBaseline,
                        sessionId, tests, issueId, _context?.QcRecordId, Description, Notes, row.Blackout, reason) { RecycleNote = RecycleNoteFor(row) }, progress, cts.Token);
                    saved.Add(result.SeriesId);
                    row.Status = "Saved";
                    row.Include = false;   // a retry after a later failure must not save it twice
                }
                catch (OperationCanceledException)
                {
                    row.Status = "Cancelled";
                    ValidationMessage = "Saving was cancelled; nothing was kept for the series being saved.";
                    return;
                }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException
                                              or DicomException or Microsoft.Data.Sqlite.SqliteException)
                {
                    row.Status = "Not saved";
                    ValidationMessage = $"{row.Title}: {e.Message}";
                    LogService.Warn("An image series could not be saved.", e);
                    return;
                }
                before += row.Series.Slices.Count;
            }
        }
        finally
        {
            Result = saved;
            IsSaving = false;
            _saveCts = null;
        }
        CloseAs(saved: true);
    }

    [RelayCommand]
    private void Cancel()
    {
        if (_saveCts is { } running)
        {
            running.Cancel();
            return;
        }
        CloseAs(saved: Result.Count > 0);
    }

    /// <summary>
    /// Shown in a side sheet (the DICOM Viewer page's Save series, DCM-03) rather than a dialog: Save and Cancel close the sheet.
    /// </summary>
    public SideSheetState<SaveSeriesViewModel>? Sheet { get; init; }

    /// <summary>Shows a series in the viewer's active pane when its row is ticked (the side sheet, so the physicist sees what they save).</summary>
    public Action<ImportedSeries>? ShowSeries { get; init; }

    private void CloseAs(bool saved)
    {
        if (Sheet is { } sheet) sheet.Close(saved);
        else _dialog.Close(this, new CloseDialogOptions { Success = saved });
    }
}
