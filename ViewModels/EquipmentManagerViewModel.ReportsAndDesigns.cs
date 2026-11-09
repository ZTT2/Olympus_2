using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class EquipmentManagerViewModel
{
    // ------------------------------------------------------------- reports and shielding designs

    /// <summary>Report files attached to the selected unit (surveys, acceptance tests …).</summary>
    public BulkObservableCollection<UnitReport> Reports { get; } = new();
    public FlatTreeDataGridSource<UnitReport> ReportSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedReport), nameof(CanDeleteReport))]
    private UnitReport? _selectedReport;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoReports))] private int _reportCount;

    public bool HasSelectedReport => SelectedReport is not null;
    public bool CanDeleteReport => HasSelectedReport && CanEdit;
    public bool ShowNoReports => UnitSelected && ReportCount == 0;

    /// <summary>The selected unit's shielding designs.</summary>
    public BulkObservableCollection<ShieldingDesign> Designs { get; } = new();
    public FlatTreeDataGridSource<ShieldingDesign> DesignSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDesign), nameof(SelectedDesignSummary))]
    private ShieldingDesign? _selectedDesign;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoDesigns))] private int _designCount;

    public bool HasSelectedDesign => SelectedDesign is not null;
    public bool ShowNoDesigns => UnitSelected && DesignCount == 0;

    public string SelectedDesignSummary => SelectedDesign is not { } d
        ? string.Empty
        : string.Join(" · ", new[]
        {
            d.DesignType, d.Status, d.Designer is { Length: > 0 } who ? $"Designed by {who}" : null,
            d.PatientsPerWeek is { } n ? $"{n.ToString("0.#", CultureInfo.CurrentCulture)} patients/week" : null
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

    partial void OnUnitSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowNoReports));
        OnPropertyChanged(nameof(ShowNoDesigns));
    }

    /// <summary>The unit the reports and designs were last loaded for.</summary>
    private int? _reportsUnitId;

    private void LoadReportsAndDesigns(Units? unit)
    {
        var unitId = unit is not null && IsVisible(unit.SiteID) ? unit.id : null;
        if (_reportsUnitId != unitId)
        {
            _reportsUnitId = unitId;   // the rows of another unit must never stay on screen
            Reports.Clear();
            Designs.Clear();
            ReportCount = 0;
            DesignCount = 0;
            SelectedReport = null;
            SelectedDesign = null;
        }

        if (unitId is not { } id)
        {
            Loading.Forget("the reports");
            Loading.Forget("the shielding designs");
            return;
        }

        _ = Loading.Run("the reports", () => UnitReportManager.GetReports(id), reports =>
        {
            Reports.ReplaceAll(reports);
            ReportCount = Reports.Count;
            SelectedReport = null;
        });
        _ = Loading.Run("the shielding designs", () => ShieldingManager.GetDesignsForUnit(id), designs =>
        {
            Designs.ReplaceAll(designs);
            DesignCount = Designs.Count;
            SelectedDesign = null;
        });
    }

    private Units? SelectedUnitItem => SourceUnit?.RowSelection?.SelectedItem;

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

        ShowDocument(report.Title ?? "Report", file);
    }

    [RelayCommand]
    private void AddReport()
    {
        if (IsReadOnly || SelectedUnitItem is not { id: not null } unit) return;
        var editor = new UnitReportEditorViewModel(Dialog, unit);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                LoadReportsAndDesigns(unit);
                NotifyUser("Reports", "Report added");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteReport()
    {
        if (IsReadOnly || SelectedReport is not { } report || SelectedUnitItem is not { } unit) return;
        Dialog.CreateDialog($"Delete \"{report.Title}\"?", "The report and its file in Olympus will be permanently removed.")
            .WithPrimaryButton("Delete", () =>
                {
                    Try("Reports", () => UnitReportManager.DeleteReport(report), "Report deleted", "Could not delete the report.");
                    Dialog.Close(true);
                    LoadReportsAndDesigns(unit);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Creates the selected shielding design's PDF report and shows it in the document viewer.</summary>
    [RelayCommand]
    private async Task ViewDesignReport()
    {
        if (SelectedDesign?.DesignID is not { } designId || SelectedUnitItem is not { } unit ||
            Source.RowSelection?.SelectedItem is not { } site || !IsVisible(site.SiteID))
            return;

        try
        {
            var design = ShieldingManager.GetDesign(designId)
                         ?? throw new InvalidOperationException("The design no longer exists.");
            var data = ShieldingReportService.CreateData(site, unit, design);
            var file = Path.Combine(Path.GetTempPath(), "Olympus", "Reports",
                ExportService.DefaultFileName(site, unit, "Shielding Design", design.Revision, ".pdf"));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var pdf = await Task.Run(() => ShieldingReportService.GeneratePdf(data));
            await File.WriteAllBytesAsync(file, pdf);
            ShowDocument($"{design.Name} ({design.RevisionDisplay})", file);
        }
        catch (Exception e)
        {
            // Async, so it can't go through Try: same logging and message rules as Attempt.
            const string fallback = "Could not create the design report.";
            LogService.Error($"{nameof(EquipmentManagerViewModel)}: {fallback}", e);
            NotifyUser("Shielding designs", UserMessages.For(e, fallback), success: false);
        }
    }

    private void ShowDocument(string title, string file)
    {
        var viewer = new DocumentViewerViewModel(Dialog, title, file);
        Dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    [RelayCommand]
    private void AddNewUnit()
    {
        if (IsReadOnly || Source.RowSelection?.SelectedItem is not { } site) return;
        OpenUnitEditor(site, null);
    }

    [RelayCommand]
    private void EditSelectedUnit()
    {
        if (IsReadOnly || Source.RowSelection?.SelectedItem is not { } site ||
            SourceUnit.RowSelection?.SelectedItem is not { } unit) return;
        OpenUnitEditor(site, unit);
    }

    private void OpenUnitEditor(Sites site, Units? unit)
    {
        var editor = new UnitEditorViewModel(Dialog, site, unit);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                RefreshUnits();
                NotifyUser("Unit Manager", unit is null ? "Unit added" : "Unit saved");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteSelectedUnit()
    {
        if (IsReadOnly) return;
        var unit = SourceUnit.RowSelection?.SelectedItem;
        if (unit is null) return;

        Dialog.CreateDialog("Delete the selected unit?", "WARNING: This action cannot be undone")
            .WithPrimaryButton("Delete", () =>
                {
                    // Previously this called DeleteSite(unit.id), which deleted the *site*
                    // whose ID happened to match the unit's ID.
                    // A unit with signed tests or signed shielding verifications can't be deleted: the refusal
                    // message reaches the user through Try.
                    if (!Try("Unit Manager", () => EquipmentManager.DeleteUnit(unit.id), "Unit deleted successfully",
                            "Could not delete the unit."))
                    {
                        Dialog.Close(false);
                        return;
                    }

                    Dialog.Close(true);
                    RefreshUnits();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () =>
                Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Re-reads sites into the existing collection (the grid updates in place).</summary>
    private void RefreshSites()
    {
        _ = Loading.Run("the sites", () => EquipmentManager.GetSites(), sites =>
        {
            SiteList.ReplaceAll(sites.Where(s => IsVisible(s.SiteID)));
            UpdateSelectedSite();
        });
    }

    /// <summary>Re-reads units in place so the selected site stays selected, then refreshes counts.</summary>
    private void RefreshUnits()
    {
        _ = Loading.Run("the units", () => EquipmentManager.GetUnits(), units =>
        {
            UnitList.ReplaceAll(units.Where(u => IsVisible(u.SiteID)));
            UpdateSelectedSite();
        });
    }
}
