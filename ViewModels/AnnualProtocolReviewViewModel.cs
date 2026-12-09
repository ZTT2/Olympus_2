using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Annual Protocol Review dialog of a CT or MR unit (Protocols tab; glossary: annual protocol review): each protocol now
/// against the earlier annual review picked under Compare with (by default the latest one before today) and against the
/// reference set, with what changed, what was added or removed and the values out of range flagged. Save PDF and Save CSV
/// export the comparison; Record Annual Review (staff) stores the protocols as reviewed today with the reviewer and notes.
/// </summary>
public partial class AnnualProtocolReviewViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;
    private readonly Func<DateTime> _today;
    private readonly ReferenceModel? _model;
    private readonly IReadOnlyList<double> _dlpLevels;
    private readonly string _siteName;
    private List<ProtocolSnapshot> _current = new();

    public AnnualProtocolReviewViewModel(DialogManager dialog, Units unit, ClinicalProtocolKind kind, bool canEdit, Func<DateTime>? today = null)
    {
        _dialog = dialog;
        _unit = unit;
        Kind = kind;
        CanRecord = canEdit;
        _today = today ?? (() => DateTime.Today);
        _model = kind == ClinicalProtocolKind.Ct ? ReferenceDataManager.GetReferenceModel(unit.ReferenceModelID) : null;
        _dlpLevels = kind == ClinicalProtocolKind.Ct ? DoseNotificationLevels.GetAll().GetValueOrDefault(DoseReport.Ct) ?? Array.Empty<double>() : Array.Empty<double>();
        _siteName = EquipmentManager.GetSites().FirstOrDefault(s => s.SiteID == unit.SiteID)?.Name ?? "Site";
        _reviewer = AuditTrail.CurrentUserName;
        _reviewDate = _today().Date;
        LoadData(keepBaseline: false);
    }

    public ClinicalProtocolKind Kind { get; }
    public bool CanRecord { get; }

    public string UnitLabel => ExportService.UnitLabel(_unit) + (string.IsNullOrWhiteSpace(_unit.Room) ? "" : $" ({_unit.Room})");

    public string Lead =>
        $"The {ClinicalProtocolFields.KindText(Kind)} protocols of the {UnitLabel} now, against an earlier annual review and the reference set " +
        "(the reference model's defaults for the ACR protocols, the ACR CTDIvol values or the practice level, and the CT notification levels).";

    /// <summary>The unit's earlier annual reviews of this kind, newest first.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasReviews), nameof(HasNoReviews))]
    private IReadOnlyList<ProtocolReview> _reviews = Array.Empty<ProtocolReview>();

    public bool HasReviews => Reviews.Count > 0;
    public bool HasNoReviews => !HasReviews;

    /// <summary>The review the protocols are compared with.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(BaselineNotes), nameof(HasBaselineNotes))]
    private ProtocolReview? _baseline;

    public string BaselineNotes => Baseline?.Notes is { } n ? $"Notes of that review: {n}" : "";
    public bool HasBaselineNotes => !string.IsNullOrWhiteSpace(Baseline?.Notes);

    partial void OnBaselineChanged(ProtocolReview? value) => Compare();

    /// <summary>Every row of the comparison.</summary>
    public IReadOnlyList<ProtocolReviewRow> AllRows { get; private set; } = Array.Empty<ProtocolReviewRow>();

    /// <summary>The rows shown: all, or only the changed and flagged ones.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasRows), nameof(ShowEmpty))]
    private IReadOnlyList<ProtocolReviewRow> _rows = Array.Empty<ProtocolReviewRow>();

    public bool HasRows => Rows.Count > 0;
    public bool ShowEmpty => !HasRows;

    public string EmptyText => AllRows.Count == 0 ? "The unit has no protocols yet." : "Nothing changed or flagged since that review.";

    [ObservableProperty] private string _summaryText = "";

    [ObservableProperty] private bool _onlyChanges;

    partial void OnOnlyChangesChanged(bool value) => ShowRows();

    [ObservableProperty] private string? _message;

    /// <summary>A review was recorded: the Protocols tab reloads when the dialog closes.</summary>
    public bool Recorded { get; private set; }

    // ------------------------------------------------------------------ comparing

    /// <summary>Reads the unit's protocols and reviews; the baseline is the latest review before today unless one is kept.</summary>
    private void LoadData(bool keepBaseline)
    {
        if (_unit.id is not { } unitId) return;
        _current = ClinicalProtocols.GetForUnit(unitId).Where(p => p.Kind == Kind).Select(ProtocolSnapshot.From).ToList();
        var keep = keepBaseline ? Baseline?.Id : null;
        Reviews = ProtocolReviews.ForUnit(unitId).Where(r => r.Kind == Kind).ToList();
        var pick = Reviews.FirstOrDefault(r => r.Id == keep) ?? DefaultBaseline(Reviews, _today());
        if (ReferenceEquals(pick, Baseline)) Compare();
        else Baseline = pick;
    }

    /// <summary>The latest review before <paramref name="today"/>; else the latest one (only today's).</summary>
    public static ProtocolReview? DefaultBaseline(IReadOnlyList<ProtocolReview> reviews, DateTime today) =>
        ProtocolReviews.LatestOnOrBefore(reviews, today.Date.AddDays(-1)) ?? ProtocolReviews.LatestOnOrBefore(reviews, DateTime.MaxValue);

    private void Compare()
    {
        AllRows = ProtocolReviewComparison.Build(Kind, _current, Baseline?.Protocols, _model, _dlpLevels);
        SummaryText = ProtocolReviewComparison.Summary(AllRows);
        ShowRows();
    }

    private void ShowRows()
    {
        Rows = OnlyChanges ? AllRows.Where(r => r.IsChangedOrFlagged).ToList() : AllRows;
        OnPropertyChanged(nameof(EmptyText));
    }

    // ------------------------------------------------------------------ recording

    /// <summary>The Record Annual Review form is open.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowRecordButton))] private bool _isRecording;

    public bool ShowRecordButton => CanRecord && !IsRecording;

    [ObservableProperty] private string? _reviewer;
    [ObservableProperty] private DateTime? _reviewDate;
    [ObservableProperty] private string? _notes;

    [RelayCommand]
    private void StartRecord()
    {
        if (!CanRecord) return;
        Message = null;
        IsRecording = true;
    }

    [RelayCommand]
    private void CancelRecord()
    {
        IsRecording = false;
        Message = null;
    }

    [RelayCommand]
    private void SaveReview()
    {
        if (!CanRecord || _unit.id is not { } unitId) return;
        var date = ReviewDate ?? default;
        if (ProtocolReviews.Problem(Reviewer, date, _today()) is { } problem)
        {
            Message = problem;
            return;
        }

        Message = Attempt(() => ProtocolReviews.Record(unitId, Kind, date, Reviewer!, Notes, _today()), "Could not record the annual review.");
        if (Message is not null) return;
        Recorded = true;
        IsRecording = false;
        Notes = null;
        LoadData(keepBaseline: true);
        Message = $"Annual review of {date.ToIsoDay()} recorded.";
    }

    // ------------------------------------------------------------------ exporting

    /// <summary>Test seam: shows the save dialog and writes what the last argument makes (<see cref="ExportService.SaveAsync"/>).</summary>
    internal Func<string, string, FilePickerFileType, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } =
        (title, name, type, produce) => ExportService.SaveAsync(null, title, name, type, produce);

    [RelayCommand]
    private async Task SavePdf()
    {
        Message = null;
        var report = new ProtocolReviewReport(UnitLabel, _siteName, Kind, Baseline, AllRows, DateTime.Now);
        string? saved = null;
        Message = await AttemptAsync(async () => saved = await SaveFile("Save Protocol Review", FileName("pdf"), ExportService.PdfFile,
            () => Task.Run(() => ProtocolReviewReportService.GeneratePdf(report with { Letterhead = PracticeBrandManager.LoadLetterhead() }))),
            "Could not make the protocol review PDF.");
        if (Message is null && saved is not null) Message = $"Saved {System.IO.Path.GetFileName(saved)}.";
    }

    [RelayCommand]
    private async Task SaveCsv()
    {
        Message = null;
        var rows = AllRows;
        string? saved = null;
        Message = await AttemptAsync(async () => saved = await SaveFile("Save Protocol Review", FileName("csv"), ExportService.CsvFile,
            () => Task.FromResult(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(ProtocolReviewComparison.ToCsv(rows))).ToArray())),
            "Could not save the protocol review CSV.");
        if (Message is null && saved is not null) Message = $"Saved {System.IO.Path.GetFileName(saved)}.";
    }

    private string FileName(string extension) => ProtocolReviewReportService.DefaultFileName(_siteName, ExportService.UnitLabel(_unit), _today(), extension);

    [RelayCommand]
    private void Close()
    {
        if (Recorded) _dialog.Close(this, new CloseDialogOptions { Success = true });
        else _dialog.Close(this);
    }
}
