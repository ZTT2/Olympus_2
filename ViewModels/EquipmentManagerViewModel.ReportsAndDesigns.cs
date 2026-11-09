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
    public ObservableCollection<UnitReport> Reports { get; } = new();
    public FlatTreeDataGridSource<UnitReport> ReportSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedReport), nameof(CanDeleteReport))]
    private UnitReport? _selectedReport;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoReports))] private int _reportCount;

    public bool HasSelectedReport => SelectedReport is not null;
    public bool CanDeleteReport => HasSelectedReport && CanEdit;
    public bool ShowNoReports => UnitSelected && ReportCount == 0;

    /// <summary>The selected unit's shielding designs.</summary>
    public ObservableCollection<ShieldingDesign> Designs { get; } = new();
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

    private void LoadReportsAndDesigns(Units? unit)
    {
        Reports.Clear();
        Designs.Clear();
        if (unit?.id is { } unitId && IsVisible(unit.SiteID))
        {
            try
            {
                foreach (var r in new UnitReportManager().GetReports(unitId)) Reports.Add(r);
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Olympus] Could not load reports: {e.Message}");
            }

            try
            {
                foreach (var d in new ShieldingManager().GetDesignsForUnit(unitId)) Designs.Add(d);
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Olympus] Could not load shielding designs: {e.Message}");
            }
        }

        ReportCount = Reports.Count;
        DesignCount = Designs.Count;
        SelectedReport = null;
        SelectedDesign = null;
    }

    private Units? SelectedUnitItem => SourceUnit?.RowSelection?.SelectedItem;

    /// <summary>Opens the selected report's file in the document viewer.</summary>
    [RelayCommand]
    private void ViewReport()
    {
        if (SelectedReport is not { } report) return;
        if (report.ResolvedFile is not { } file)
        {
            Notify("Reports", "The report file could not be found.", success: false);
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
                Notify("Reports", "Report added");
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
                    try
                    {
                        new UnitReportManager().DeleteReport(report);
                        Notify("Reports", "Report deleted");
                    }
                    catch (Exception e)
                    {
                        Notify("Reports", $"Could not delete the report: {e.Message}", success: false);
                    }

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
            var design = new ShieldingManager().GetDesign(designId)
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
            Notify("Shielding designs", $"Could not create the design report: {e.Message}", success: false);
        }
    }

    private void ShowDocument(string title, string file)
    {
        var viewer = new DocumentViewerViewModel(Dialog, title, file);
        Dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    private void Notify(string title, string message, bool success = true)
    {
        var toast = Toast.CreateToast(title).WithContent(message).DismissOnClick();
        if (success) toast.ShowSuccess();
        else toast.Show();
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
                Notify("Unit Manager", unit is null ? "Unit added" : "Unit saved");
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
                    try
                    {
                        new EquipmentManager().DeleteUnit(unit.id);
                    }
                    catch (InvalidOperationException e)
                    {
                        // A unit with signed tests or signed shielding verifications can't be deleted.
                        Toast.CreateToast("Unit Manager")
                            .WithContent(e.Message)
                            .DismissOnClick()
                            .Show();
                        Dialog.Close(false);
                        return;
                    }

                    Toast.CreateToast("Unit Manager")
                        .WithContent("Unit deleted successfully")
                        .DismissOnClick()
                        .ShowSuccess();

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
        try
        {
            var sites = new EquipmentManager().GetSites();
            SiteList.Clear();
            foreach (var site in sites.Where(s => IsVisible(s.SiteID)))
                SiteList.Add(site);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not reload sites: {e.Message}");
        }

        UpdateSelectedSite();
    }

    /// <summary>Re-reads units in place so the selected site stays selected, then refreshes counts.</summary>
    private void RefreshUnits()
    {
        try
        {
            var units = new EquipmentManager().GetUnits();
            UnitList.Clear();
            foreach (var unit in units.Where(u => IsVisible(u.SiteID)))
                UnitList.Add(unit);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not reload units: {e.Message}");
        }

        UpdateSelectedSite();
    }
}
