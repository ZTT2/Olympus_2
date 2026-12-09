using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>The console's layout: workspaces, the collapsible phase bar, ABCDE rail and score strip, the Resus bay sheet.</summary>
public sealed partial class SimMedViewModel
{
    [ObservableProperty] private SimMedWorkspace _workspace = SimMedWorkspace.Run;
    [ObservableProperty] private SimMedPlanView _planView = SimMedPlanView.Timeline;
    [ObservableProperty] private bool _isPhaseBarCollapsed;
    [ObservableProperty] private bool _isRailCollapsed;
    [ObservableProperty] private bool _isScoreCollapsed;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(CloseBayCommand))] private bool _isBayOpen;
    [ObservableProperty] private ResusBayItem _bayItem = ResusBayItem.IvPole;

    // One bool per choice for the segmented controls and the views that show one at a time.
    public bool IsPrepare { get => Workspace == SimMedWorkspace.Prepare; set { if (value) Workspace = SimMedWorkspace.Prepare; } }
    public bool IsRun { get => Workspace == SimMedWorkspace.Run; set { if (value) Workspace = SimMedWorkspace.Run; } }
    public bool IsTreat { get => Workspace == SimMedWorkspace.Treat; set { if (value) Workspace = SimMedWorkspace.Treat; } }
    public bool IsImaging { get => Workspace == SimMedWorkspace.Imaging; set { if (value) Workspace = SimMedWorkspace.Imaging; } }
    public bool IsAssess { get => Workspace == SimMedWorkspace.Assess; set { if (value) Workspace = SimMedWorkspace.Assess; } }
    public bool IsPlan { get => Workspace == SimMedWorkspace.Plan; set { if (value) Workspace = SimMedWorkspace.Plan; } }

    public bool IsTimelineView { get => PlanView == SimMedPlanView.Timeline; set { if (value) PlanView = SimMedPlanView.Timeline; } }
    public bool IsScoreView { get => PlanView == SimMedPlanView.Score; set { if (value) PlanView = SimMedPlanView.Score; } }
    public bool IsReviewView { get => PlanView == SimMedPlanView.Review; set { if (value) PlanView = SimMedPlanView.Review; } }
    public bool IsRunsView { get => PlanView == SimMedPlanView.Runs; set { if (value) PlanView = SimMedPlanView.Runs; } }

    /// <summary>The timeline and score share one layout; Review and Runs have their own.</summary>
    public bool IsChartView => PlanView is SimMedPlanView.Timeline or SimMedPlanView.Score;

    public bool IsBayBed => BayItem == ResusBayItem.Bed;
    public bool IsBayMonitor => BayItem == ResusBayItem.Monitor;
    public bool IsBayIvPole => BayItem == ResusBayItem.IvPole;
    public bool IsBayBloodValves => BayItem == ResusBayItem.BloodValves;
    public bool IsBayCrashCart => BayItem == ResusBayItem.CrashCart;
    public bool IsBayAirwayTrolley => BayItem == ResusBayItem.AirwayTrolley;
    public bool IsBayWarmer => BayItem == ResusBayItem.Warmer;
    public bool IsBayCtDoor => BayItem == ResusBayItem.CtDoor;

    public string BayItemTitle => BayItem switch
    {
        ResusBayItem.Bed => "Bed and patient",
        ResusBayItem.Monitor => "Monitor (screen 2)",
        ResusBayItem.IvPole => "IV pole: pumps A to D",
        ResusBayItem.BloodValves => "Blood valves under the bed",
        ResusBayItem.CrashCart => "Crash cart",
        ResusBayItem.AirwayTrolley => "Airway trolley",
        ResusBayItem.Warmer => "Warmer and cooling",
        _ => "Door to CT",
    };

    partial void OnWorkspaceChanged(SimMedWorkspace value)
    {
        IsBayOpen = false;
        OnPropertyChanged(nameof(IsPrepare));
        OnPropertyChanged(nameof(IsRun));
        OnPropertyChanged(nameof(IsTreat));
        OnPropertyChanged(nameof(IsImaging));
        OnPropertyChanged(nameof(IsAssess));
        OnPropertyChanged(nameof(IsPlan));
        WorkspaceShownChanged();
        if (value == SimMedWorkspace.Plan) RefreshLiveReview();   // Plan's review followed the run only while on screen (SMD-04)
    }

    partial void OnIsBayOpenChanged(bool value) => WorkspaceShownChanged();

    partial void OnPlanViewChanged(SimMedPlanView value)
    {
        OnPropertyChanged(nameof(IsTimelineView));
        OnPropertyChanged(nameof(IsScoreView));
        OnPropertyChanged(nameof(IsReviewView));
        OnPropertyChanged(nameof(IsRunsView));
        OnPropertyChanged(nameof(IsChartView));
        if (value == SimMedPlanView.Runs) RefreshSavedRuns();
    }

    partial void OnBayItemChanged(ResusBayItem value)
    {
        foreach (var name in new[] { nameof(IsBayBed), nameof(IsBayMonitor), nameof(IsBayIvPole), nameof(IsBayBloodValves),
                     nameof(IsBayCrashCart), nameof(IsBayAirwayTrolley), nameof(IsBayWarmer), nameof(IsBayCtDoor), nameof(BayItemTitle) })
            OnPropertyChanged(name);
    }

    [RelayCommand]
    private void ToggleBay()
    {
        if (IsBayOut) PopOut(SimMedPanel.Bay);   // its window to the front
        else IsBayOpen = !IsBayOpen;
    }

    [RelayCommand]
    private void ShowBayItem(ResusBayItem item)
    {
        BayItem = item;
        if (IsBayOut) PopOut(SimMedPanel.Bay);
        else IsBayOpen = true;
    }

    [RelayCommand]
    private void TogglePhaseBar() => IsPhaseBarCollapsed = !IsPhaseBarCollapsed;

    [RelayCommand]
    private void ToggleRail() => IsRailCollapsed = !IsRailCollapsed;

    [RelayCommand]
    private void ToggleScore() => IsScoreCollapsed = !IsScoreCollapsed;

    /// <summary>Shows lead V1 under lead II on the patient monitor (for Brugada and other V1 teaching).</summary>
    public bool ShowV1
    {
        get => Monitor.ShowV1;
        set
        {
            if (Monitor.ShowV1 == value) return;
            Monitor.ShowV1 = value;
            OnPropertyChanged();
        }
    }
}
