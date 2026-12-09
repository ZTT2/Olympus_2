using System;
using System.Collections.Generic;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The selected unit's Reports tab (Equipment Manager; view only in the Client Report Viewer): the report files
/// attached to the unit (surveys, acceptance tests …), with View, Add and Delete. The page tells it which unit is
/// selected and reads the reports only while the tab is shown.
/// </summary>
public sealed partial class UnitReportsViewModel : UnitTabViewModel<List<UnitReport>>
{
    public UnitReportsViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
        : base("the reports", dialog, readOnly, notify)
    {
        ReportSource = new FlatTreeDataGridSource<UnitReport>(Reports)
            .WithReadOnlyText("Date", r => r.ReportDateDisplay)
            .WithReadOnlyText("Report", r => r.Title)
            .WithReadOnlyText("Type", r => r.ReportType)
            .WithReadOnlyText("File", r => r.FileType);
        ReportSource.RowSelection!.SelectionChanged += (_, _) => SelectedReport = ReportSource.RowSelection?.SelectedItem;
    }

    public bool CanEdit => !IsReadOnly;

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

    protected override void ShowUnitSelected(bool selected) => UnitSelected = selected;

    protected override void ClearRows()
    {
        Reports.Clear();
        ReportCount = 0;
        SelectedReport = null;
    }

    protected override Func<List<UnitReport>> ReadFor(int unitId) => () => UnitReportManager.GetReports(unitId);

    protected override void ShowRows(List<UnitReport> reports)
    {
        Reports.ReplaceAll(PendingDeletes.Current.Visible(reports, "UnitReports", r => r.Id));   // hidden while Undo is offered
        ReportCount = Reports.Count;
        SelectedReport = null;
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

        ShowDocument(Dialog, report.Title ?? "Report", file);
    }

    [RelayCommand]
    private void AddReport()
    {
        if (IsReadOnly || Unit is not { id: not null } unit) return;
        var editor = new UnitReportEditorViewModel(Dialog, unit);
        Dialog.CreateDialog(editor)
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
        if (IsReadOnly || SelectedReport is not { Id: { } id } report || Unit is null) return;
        Dialog.CreateDialog($"Delete \"{report.Title}\"?", "The report and its file in Olympus will be removed. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    DeleteWithUndo("Reports", "UnitReports", id, $"report \"{report.Title}\"",
                        () => UnitReportManager.DeleteReport(report), () => Load(Unit), "Could not delete the report.");
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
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
