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
        if (SelectedUnitItem is not { id: { } id }) return;
        _ = Loading.Run("the unit's last test", () => EquipmentManager.GetUnit(id), fresh =>
        {
            // Retry runs this later: only the unit still selected is updated.
            if (fresh is null || SelectedUnitItem is not { } unit || unit.id != id) return;
            unit.LastTested = fresh.LastTested;
            unit.CurrentStatus = fresh.CurrentStatus;
            SelectedUnitLastTestDate = unit.LastTested?.ToString("d", CultureInfo.CurrentCulture) ?? "Never";
            SelectedUnitCurrentTestStatus = unit.CurrentStatus;
            UpdateSelectedUnitDue(unit);
        });
    }

    /// <summary>The unit the next-due text was last worked out for.</summary>
    private int? _dueUnitId;

    private void UpdateSelectedUnitDue(Units? unit)
    {
        var unitId = unit?.id;
        if (unit is null || _dueUnitId != unitId)
        {
            _dueUnitId = unitId;   // the due date of another unit must never stay on screen
            SelectedUnitNextDue = null;
            SelectedUnitTestInterval = null;
        }

        if (unit is null)
        {
            Loading.Forget("the test schedule");
            return;
        }

        _ = Loading.Run("the test schedule", () => Olympus_2.Models.Testing.TestSchedule.GetIntervals(), intervals =>
        {
            if (SelectedUnitItem is not { } current || current.id != unitId) return;
            var due = Olympus_2.Models.Testing.TestSchedule.Evaluate(current, intervals, DateTime.Today);
            SelectedUnitTestInterval = due.IntervalText;
            SelectedUnitNextDue = due.State switch
            {
                Olympus_2.Models.Testing.DueState.NotScheduled => "Not scheduled",
                Olympus_2.Models.Testing.DueState.NeverTested => "Now (never tested)",
                _ => $"{due.NextDueDisplay} · {due.StateText}"
            };
        });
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
        Loading.Forget("the unit's last test");   // a failed refresh of the unit no longer selected is dropped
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
