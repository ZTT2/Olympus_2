using System;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The selected unit's Reports tab (Equipment Manager; view only in the Client Report Viewer): the report files
/// attached to the unit (surveys, acceptance tests …), with View, Add and Delete. The page tells it which unit is
/// selected and reads the reports only while the tab is shown.
/// </summary>
public sealed partial class UnitReportsViewModel : ViewModelBase
{
    private const string What = "the reports";

    private readonly DialogManager _dialog;
    private readonly Action<string, string, bool> _notify;
    private Units? _unit;

    /// <summary>The unit the reports were last loaded for.</summary>
    private int? _reportsUnitId;

    public UnitReportsViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
    {
        _dialog = dialog;
        _notify = notify;
        IsReadOnly = readOnly;
        ReportSource = new FlatTreeDataGridSource<UnitReport>(Reports)
            .WithReadOnlyText("Date", r => r.ReportDateDisplay)
            .WithReadOnlyText("Report", r => r.Title)
            .WithReadOnlyText("Type", r => r.ReportType)
            .WithReadOnlyText("File", r => r.FileType);
        ReportSource.RowSelection!.SelectionChanged += (_, _) => SelectedReport = ReportSource.RowSelection?.SelectedItem;
    }

    /// <summary>The tab has no toasts of its own: they go to the page that hosts it.</summary>
    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;

    /// <summary>True once the reports of the selected unit have been read since it was selected.</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>Report files attached to the selected unit (surveys, acceptance tests …).</summary>
    public BulkObservableCollection<UnitReport> Reports { get; } = new();
    public FlatTreeDataGridSource<UnitReport> ReportSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedReport), nameof(CanDeleteReport))]
    private UnitReport? _selectedReport;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoReports))] private int _reportCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoReports))] private bool _unitSelected;

    public bool HasSelectedReport => SelectedReport is not null;
    public bool CanDeleteReport => HasSelectedReport && CanEdit;
    public bool ShowNoReports => UnitSelected && ReportCount == 0;

    /// <summary>
    /// Shows <paramref name="unit"/> (null for none) without reading its reports yet; they are read by
    /// <see cref="Load"/> or <see cref="EnsureLoaded"/>. Another unit's reports never stay on screen.
    /// </summary>
    public void SetUnit(Units? unit)
    {
        _unit = unit;
        UnitSelected = unit is not null;
        IsLoaded = false;
        var unitId = unit?.id;
        if (_reportsUnitId != unitId)
        {
            _reportsUnitId = unitId;   // the rows of another unit must never stay on screen
            Reports.Clear();
            ReportCount = 0;
            SelectedReport = null;
            Loading.Forget(What);      // a failed load of the unit no longer selected is dropped
        }

        if (unitId is null) Loading.Forget(What);
    }

    /// <summary>Shows <paramref name="unit"/> and reads its reports now.</summary>
    public void Load(Units? unit)
    {
        SetUnit(unit);
        Read();
    }

    /// <summary>Reads the selected unit's reports unless they have been read since it was selected.</summary>
    public void EnsureLoaded()
    {
        if (!IsLoaded) Read();
    }

    private void Read()
    {
        if (_reportsUnitId is not { } id) return;
        _ = Loading.Run(What, () => UnitReportManager.GetReports(id), reports =>
        {
            Reports.ReplaceAll(reports);
            ReportCount = Reports.Count;
            SelectedReport = null;
            IsLoaded = true;
        });
    }

    /// <summary>Opens the selected report's file in the document viewer.</summary>
    [RelayCommand]
    private void ViewReport()
    {
        if (SelectedReport is not { } report) return;
        if (report.ResolvedFile is not { } file)
        {
            NotifyUser("Reports", "The report file could not be found.", success: false);
            return;
        }

        ShowDocument(_dialog, report.Title ?? "Report", file);
    }

    [RelayCommand]
    private void AddReport()
    {
        if (IsReadOnly || _unit is not { id: not null } unit) return;
        var editor = new UnitReportEditorViewModel(_dialog, unit);
        _dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                Load(unit);
                NotifyUser("Reports", "Report added");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteReport()
    {
        if (IsReadOnly || SelectedReport is not { } report || _unit is not { } unit) return;
        _dialog.CreateDialog($"Delete \"{report.Title}\"?", "The report and its file in Olympus will be permanently removed.")
            .WithPrimaryButton("Delete", () =>
                {
                    Try("Reports", () => UnitReportManager.DeleteReport(report), "Report deleted", "Could not delete the report.");
                    _dialog.Close(true);
                    Load(unit);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Shows a file in the document viewer dialog (also used by the Shielding Designs tab).</summary>
    internal static void ShowDocument(DialogManager dialog, string title, string file)
    {
        var viewer = new DocumentViewerViewModel(dialog, title, file);
        dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }
}
