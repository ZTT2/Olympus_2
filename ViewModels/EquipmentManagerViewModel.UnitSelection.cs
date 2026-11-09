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
    // ------------------------------------------------------------- testing

    /// <summary>The selected unit's Testing, Performance and Reference Comparisons tabs.</summary>
    public UnitTestingViewModel Testing { get; }

    /// <summary>The selected unit's Images tab (saved image series).</summary>
    public UnitImagesViewModel Images { get; }

    /// <summary>The selected unit tab (Details, Testing, Performance, Reference Comparisons, Reports).</summary>
    [ObservableProperty] private int _selectedUnitTabIndex;

    partial void OnSelectedUnitTabIndexChanged(int value) => Testing.ActiveTab = value;

    /// <summary>After a test is saved: shows the unit's new last-tested date and status without reloading the list.</summary>
    private void RefreshSelectedUnitStatus()
    {
        if (SelectedUnitItem is not { id: { } id } unit) return;
        try
        {
            if (new EquipmentManager().GetUnit(id) is not { } fresh) return;
            unit.LastTested = fresh.LastTested;
            unit.CurrentStatus = fresh.CurrentStatus;
            SelectedUnitLastTestDate = unit.LastTested?.ToString("d", CultureInfo.CurrentCulture) ?? "Never";
            SelectedUnitCurrentTestStatus = unit.CurrentStatus;
            UpdateSelectedUnitDue(unit);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not refresh the unit: {e.Message}");
        }
    }

    private void UpdateSelectedUnitDue(Units? unit)
    {
        if (unit is null)
        {
            SelectedUnitNextDue = null;
            SelectedUnitTestInterval = null;
            return;
        }

        try
        {
            var due = Olympus_2.Models.Testing.TestSchedule.Evaluate(unit, Olympus_2.Models.Testing.TestSchedule.GetIntervals(), DateTime.Today);
            SelectedUnitTestInterval = due.IntervalText;
            SelectedUnitNextDue = due.State switch
            {
                Olympus_2.Models.Testing.DueState.NotScheduled => "Not scheduled",
                Olympus_2.Models.Testing.DueState.NeverTested => "Now (never tested)",
                _ => $"{due.NextDueDisplay} · {due.StateText}"
            };
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not work out the unit's due date: {e.Message}");
            SelectedUnitNextDue = null;
            SelectedUnitTestInterval = null;
        }
    }

    /// <summary>Opens the summary of every unit of a modality at the selected site.</summary>
    [RelayCommand]
    private void ShowSiteSummary()
    {
        if (Source.RowSelection?.SelectedItem is not { } site) return;
        var units = UnitList.Where(u => u.SiteID == site.SiteID).ToList();
        var summary = new SiteSummaryViewModel(Dialog, site, units, SelectedUnitItem?.Modality);
        Dialog.CreateDialog(summary).Dismissible().Show();
    }

    private void UpdateSelectedUnit()
    {
        var unit = SourceUnit.RowSelection?.SelectedItem;
        UnitSelected = unit != null;
        SelectedUnitModality = unit?.Modality;
        SelectedUnitModel = unit?.Model;
        SelectedUnitMake = unit?.Make;
        SelectedUnitSerialNumber = unit?.SerialNumber;
        SelectedUnitModelNumber = unit?.ModelNumber;
        SelectedUnitLocalID = unit?.LocalID;
        SelectedUnitDepartment = unit?.Department;
        SelectedUnitLastTestDate = unit?.LastTested?.ToString("d", CultureInfo.CurrentCulture) ?? "Never";
        SelectedUnitCurrentTestStatus = unit?.CurrentStatus;
        UpdateSelectedUnitDue(unit);
        SelectedUnitNotes = unit?.Notes;
        SelectedUnitRoomNumber = unit?.Room;
        SelectedUnitOwner = unit?.Owner;
        SelectedUnitPhotopath = unit?.PhotoPath;
        UnitPhoto = ImageService.TryLoad(unit?.PhotoPath);
        LoadReportsAndDesigns(unit);
        Testing.Load(unit is not null && IsVisible(unit.SiteID) ? unit : null, Source.RowSelection?.SelectedItem);
        Images.Load(unit is not null && IsVisible(unit.SiteID) ? unit : null, Source.RowSelection?.SelectedItem);
    }
}
