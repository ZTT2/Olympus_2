using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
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

    /// <summary>
    /// The selected unit tab (Details, Test Results, Performance, Reference Comparisons, then Reports and Images; the
    /// Client Report Viewer has Shielding Designs before Reports).
    /// </summary>
    [ObservableProperty] private int _selectedUnitTabIndex;

    partial void OnSelectedUnitTabIndexChanged(int value)
    {
        LoadOpenedUnitTab();
        Testing.ActiveTab = TestingTabFor(value);
        if (value == ReportsTabIndex) ReportsTab.EnsureLoaded();
        if (DesignsTabIndex >= 0 && value == DesignsTabIndex) DesignsTab.EnsureLoaded();   // -1: this page has no Designs tab
        if (ServiceLogTabIndex >= 0 && value == ServiceLogTabIndex) ServiceLogTab.EnsureLoaded();
        if (ComponentsTabIndex >= 0 && value == ComponentsTabIndex) Components.EnsureLoaded();
        if (TasksTabIndex >= 0 && value == TasksTabIndex) TasksTab.EnsureLoaded();
        if (ProtocolsTabIndex >= 0 && value == ProtocolsTabIndex) Protocols.EnsureLoaded();
    }

    /// <summary>What the Details tab shows about the selected unit; null when no unit is selected.</summary>
    [ObservableProperty] private SelectedUnitDetails? _selectedUnit;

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
            if (SelectedUnit is { } details)
                SelectedUnit = details with
                {
                    LastTestDate = SelectedUnitDetails.LastTestDateText(unit), CurrentTestStatus = unit.CurrentStatus
                };
            UpdateSelectedUnitDue(unit);
            UpdateSelectedUnitStatus(unit);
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
            if (SelectedUnit is { } details) SelectedUnit = details with { NextDue = null, TestInterval = null };
        }

        if (unit is null)
        {
            Loading.Forget("the test schedule");
            return;
        }

        _ = Loading.Run("the test schedule", () => Olympus_2.Models.Testing.TestSchedule.GetIntervals(), intervals =>
        {
            if (SelectedUnitItem is not { } current || current.id != unitId || SelectedUnit is not { } details) return;
            var due = Olympus_2.Models.Testing.TestSchedule.Evaluate(current, intervals, DateTime.Today);
            SelectedUnit = details with
            {
                TestInterval = due.IntervalText,
                NextDue = due.State switch
                {
                    Olympus_2.Models.Testing.DueState.NotScheduled or Olympus_2.Models.Testing.DueState.Retired or Olympus_2.Models.Testing.DueState.Paused
                        => due.StateText,
                    Olympus_2.Models.Testing.DueState.NeverTested => "Now (never tested)",
                    _ => $"{due.NextDueDisplay} · {due.StateText}"
                }
            };
        });
    }

    /// <summary>
    /// Reads the selected unit's reference model and puts its values (kV settings, focal spots, detector…) on the Details tab, so
    /// the model never has to be looked up on the Resources page.
    /// </summary>
    private void UpdateSelectedUnitModel(Units? unit)
    {
        if (unit?.ReferenceModelID is not { } modelId)
        {
            Loading.Forget("the unit's reference model");
            return;
        }

        var unitId = unit.id;
        _ = Loading.Run("the unit's reference model", () =>
        {
            var model = ReferenceDataManager.GetReferenceModel(modelId);
            return model is null
                ? ((ReferenceModel Model, IReadOnlyList<WorkspaceSpecSection> Specs)?)null
                : (model, UnitSpecs.ModelSections(model, UnitSpecs.DatabaseLinkName));
        }, read =>
        {
            if (read is not { } r || SelectedUnitItem?.id != unitId || SelectedUnit is not { } details) return;
            SelectedUnit = details with
            {
                ReferenceModelName = r.Model.DisplayName,
                ReferenceCompleteness = UnitSpecs.Completeness(r.Model),
                ModelSpecs = r.Specs
            };
        });
    }

    /// <summary>The Details tab's Expand: the unit's facts and its reference model's values in a large dialog.</summary>
    [RelayCommand]
    private void ExpandUnitDetails()
    {
        if (SelectedUnitItem is not { } unit || SelectedUnit is not { } details) return;
        var sections = new List<WorkspaceSpecSection>
        {
            UnitSpecs.UnitSection(unit, null, details.NextDue, details.TestInterval, UnitList.Where(u => u.SiteID == unit.SiteID).ToList())
        };
        if (details.ReferenceModelName is { } name)
        {
            sections.Add(new WorkspaceSpecSection("Reference model",
                new[] { new WorkspaceFact("Model", name), new WorkspaceFact("Filled", details.ReferenceCompleteness) }));
            sections.AddRange(details.ModelSpecs);
        }

        Dialog.CreateDialog(new SpecSheetViewModel(Dialog, Units.MakeModelLabel(unit),
                string.Join(" · ", new[] { details.Modality, unit.Room, SelectedSite?.Name }.Where(s => !string.IsNullOrWhiteSpace(s))), sections))
            .Dismissible().Show();
    }

    /// <summary>Opens the summary of every unit of a modality at the selected site.</summary>
    [RelayCommand]
    private void ShowSiteSummary()
    {
        if (SelectedSite is not { } site) return;
        var units = UnitList.Where(u => u.SiteID == site.SiteID).ToList();
        var summary = new SiteSummaryViewModel(Dialog, site, units, SelectedUnitItem?.Modality);
        Dialog.CreateDialog(summary).Dismissible().Show();
    }

    private void UpdateSelectedUnit()
    {
        var unit = SelectedUnitItem;
        Loading.Forget("the unit's last test");   // a failed refresh of the unit no longer selected is dropped
        UnitSelected = unit != null;
        SelectedUnitIsRetired = unit?.IsRetired == true;
        // The due text of the same unit stays until it is worked out again (UpdateSelectedUnitDue clears another unit's).
        var sameUnitDue = unit is not null && _dueUnitId == unit.id ? SelectedUnit : null;
        SelectedUnit = unit is null
            ? null
            : SelectedUnitDetails.For(unit, UnitList.Where(u => u.SiteID == unit.SiteID)) with { NextDue = sameUnitDue?.NextDue, TestInterval = sameUnitDue?.TestInterval };
        UpdateSelectedUnitDue(unit);
        UpdateSelectedUnitModel(unit);
        UpdateSelectedUnitStatus(unit);
        _ = ShowUnitPhotoAsync(unit?.PhotoPath);
        var shown = unit is not null && IsVisible(unit.SiteID) ? unit : null;
        ShowReportsAndDesigns(shown);
        if (!LoadsUnitTabsWhenOpened)
        {
            Testing.Load(shown, SelectedSite);
            Images.Load(shown, SelectedSite);
            return;
        }

        // CRV-06: the tests and images are read when their tab is opened, not with every unit selection.
        _testingRead = _imagesRead = false;
        _lazyUnit = shown;
        LoadOpenedUnitTab();
        OnUnitSelected(shown);
    }

    /// <summary>Called after the selected unit changes on a lazy page (the Client Report Viewer's summary and tab counts).</summary>
    protected virtual void OnUnitSelected(Units? unit)
    {
    }

    /// <summary>The page reads the Test Results and Images tabs only when they are opened (the Client Report Viewer).</summary>
    protected virtual bool LoadsUnitTabsWhenOpened => false;

    /// <summary>Whether the unit tab at this index shows the testing view model (Test Results, Performance, Comparisons).</summary>
    protected virtual bool IsTestingTab(int unitTab) => unitTab is UnitTestingViewModel.TestingTab or UnitTestingViewModel.PerformanceTab
        or UnitTestingViewModel.ComparisonTab;

    /// <summary>The index of the Images tab (lazy pages only).</summary>
    protected virtual int ImagesTabIndex => -1;

    /// <summary>The testing view model's tab for a unit tab (the same number on the Equipment Manager).</summary>
    protected virtual int TestingTabFor(int unitTab) => unitTab;

    private Units? _lazyUnit;
    private bool _testingRead;
    private bool _imagesRead;

    /// <summary>On a lazy page: reads the open tab's tests or images for the selected unit, once per selection.</summary>
    private void LoadOpenedUnitTab()
    {
        if (!LoadsUnitTabsWhenOpened) return;
        var tab = SelectedUnitTabIndex;
        if (IsTestingTab(tab) && !_testingRead)
        {
            _testingRead = true;
            Testing.Load(_lazyUnit, SelectedSite);
        }

        if (tab == ImagesTabIndex && !_imagesRead)
        {
            _imagesRead = true;
            Images.Load(_lazyUnit, SelectedSite);
        }
    }

    /// <summary>Width the unit and site photos are decoded to (they are shown much smaller).</summary>
    // The photo box is 280 px high and fills it (UniformToFill): a landscape photo at 200% display scaling needs
    // about 750 px of width to stay sharp.
    private const int PhotoWidth = 960;

    private int _unitPhotoVersion;
    private CancellationTokenSource? _unitPhotoCancel;

    /// <summary>Shows the unit's photo (none when it is missing or does not decode); a later selection's photo wins.</summary>
    private async Task ShowUnitPhotoAsync(string? path)
    {
        var version = ++_unitPhotoVersion;
        _unitPhotoCancel?.Cancel();   // the earlier selection's decode is no longer wanted
        var cancel = _unitPhotoCancel = new CancellationTokenSource();
        var photo = await PhotoLoader.LoadAsync(path, PhotoWidth, cancel.Token);
        if (version == _unitPhotoVersion) UnitPhoto = photo;
    }
}
