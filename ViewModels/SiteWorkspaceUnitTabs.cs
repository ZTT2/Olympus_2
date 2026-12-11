using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.ViewModels.Boards;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// A unit's tabs in the Site Workspace that the Equipment Manager also has (SWS-02): Performance, Images, Service Log,
/// Components, Tasks and Protocols, hosted by reference: the hub makes the same tab view models the Equipment Manager uses, with
/// its own dialog host, and shows their panels. Each tab reads its rows only when it is first shown for the unit (as on the
/// Equipment Manager). <see cref="Testing"/> also runs the hub's tests (SWS-03: Start Test, Open Test, Continue).
/// </summary>
public sealed partial class SiteWorkspaceUnitTabs : ObservableObject
{
    private Units? _unit;
    private Sites? _site;
    private bool _testingRead;
    private bool _imagesRead;

    public SiteWorkspaceUnitTabs(DialogManager dialog, Action<string, string, bool> notify)
    {
        UnitTabDialogs.Register(dialog);   // the dialogs these tabs open (Add Component threw without them)
        Testing = new UnitTestingViewModel(dialog, false, notify);
        Images = new UnitImagesViewModel(dialog, false, notify);
        ServiceLog = new UnitServiceLogViewModel(dialog, false, notify);
        Components = new UnitComponentsViewModel(dialog, false, notify);
        Tasks = new UnitTasksViewModel(dialog, false, notify);
        Protocols = new UnitProtocolsViewModel(dialog, false, notify);
        Testing.Changed += Images.Refresh;   // series added or unlinked in the testing screen
    }

    public UnitTestingViewModel Testing { get; }
    public UnitImagesViewModel Images { get; }
    public UnitServiceLogViewModel ServiceLog { get; }
    public UnitComponentsViewModel Components { get; }
    public UnitTasksViewModel Tasks { get; }
    public UnitProtocolsViewModel Protocols { get; }

    /// <summary>The hosted tab on screen; null while the hub shows one of its own tabs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPerformance), nameof(IsComparisons), nameof(IsImages), nameof(IsServiceLog), nameof(IsComponents), nameof(IsTasks), nameof(IsProtocols))]
    private WorkspaceTabKind? _shown;

    public bool IsPerformance => Shown == WorkspaceTabKind.Performance;
    public bool IsComparisons => Shown == WorkspaceTabKind.Comparisons;
    public bool IsImages => Shown == WorkspaceTabKind.Images;
    public bool IsServiceLog => Shown == WorkspaceTabKind.ServiceLog;
    public bool IsComponents => Shown == WorkspaceTabKind.Components;
    public bool IsTasks => Shown == WorkspaceTabKind.Tasks;
    public bool IsProtocols => Shown == WorkspaceTabKind.Protocols;

    /// <summary>The unit whose tabs these are (null for a site's record).</summary>
    public Units? Unit => _unit;

    /// <summary>Whether <paramref name="kind"/> is one of these hosted tabs.</summary>
    public static bool IsHosted(WorkspaceTabKind kind) => kind is WorkspaceTabKind.Performance or WorkspaceTabKind.Comparisons or WorkspaceTabKind.Images or WorkspaceTabKind.ServiceLog
        or WorkspaceTabKind.Components or WorkspaceTabKind.Tasks or WorkspaceTabKind.Protocols;

    /// <summary>
    /// Shows <paramref name="unit"/> (null: none) without reading its rows; a tab reads them when it is shown. The same unit again
    /// (a reload after a save) reads the tab on screen again.
    /// </summary>
    public void SetUnit(Units? unit, Sites? site)
    {
        _unit = unit;
        _site = site;
        _testingRead = _imagesRead = false;
        ServiceLog.SetUnit(unit);
        Components.SetUnit(unit);
        Tasks.SetUnit(unit);
        Protocols.SetUnit(unit);
        if (Shown is { } shown) Show(shown);
    }

    /// <summary>
    /// Shows a tab (null: none of these), reading its rows the first time for the unit. <paramref name="seriesId"/> selects an
    /// image series on the Images tab (DCM-04).
    /// </summary>
    public void Show(WorkspaceTabKind? kind, int? seriesId = null)
    {
        Shown = kind is { } k && IsHosted(k) ? k : null;
        switch (Shown)
        {
            case WorkspaceTabKind.Performance:
                EnsureTesting();
                Testing.ActiveTab = UnitTestingViewModel.PerformanceTab;
                break;
            case WorkspaceTabKind.Comparisons:
                EnsureTesting();
                Testing.ActiveTab = UnitTestingViewModel.ComparisonTab;
                break;
            case WorkspaceTabKind.Images when seriesId is { } series:
                _imagesRead = true;
                Images.ShowSeries(_unit, series);
                break;
            case WorkspaceTabKind.Images:
                if (!_imagesRead)
                {
                    _imagesRead = true;
                    Images.Load(_unit, _site);
                }

                break;
            case WorkspaceTabKind.ServiceLog:
                ServiceLog.EnsureLoaded();
                break;
            case WorkspaceTabKind.Components:
                Components.EnsureLoaded();
                break;
            case WorkspaceTabKind.Tasks:
                Tasks.EnsureLoaded();
                break;
            case WorkspaceTabKind.Protocols:
                Protocols.EnsureLoaded();
                break;
        }
    }

    /// <summary>The unit's tests read once (Performance, and the testing screen of SWS-03).</summary>
    internal void EnsureTesting()
    {
        if (_testingRead || _unit is null) return;
        _testingRead = true;
        Testing.Load(_unit, _site);
    }

    /// <summary>Tests the hub opens for <paramref name="unit"/> (a site's Tests row may be another unit than the record's).</summary>
    internal void UseTestingUnit(Units unit, Sites site)
    {
        if (_testingRead && _unit?.id == unit.id) return;
        _testingRead = _unit?.id == unit.id;
        Testing.Load(unit, site);
    }
}
