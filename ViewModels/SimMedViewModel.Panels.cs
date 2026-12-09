using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// Pop-out panels (D153, D184): Run, Treat, Imaging, Assess, Plan, the ABCDE rail, the Resus bay and the score can each go to a window
/// of their own (one per touchscreen station); the console shows "Bring back" in its place. The page's view opens and
/// closes the windows, places them, and tells the page when one closes (<see cref="PanelWindowClosed"/>).
/// </summary>
public sealed partial class SimMedViewModel
{
    private readonly HashSet<SimMedPanel> _poppedOut = [];

    /// <summary>Asks the view to open the panel's window, or bring it to the front when it is open.</summary>
    public event EventHandler<SimMedPanel>? PanelWindowRequested;

    /// <summary>Asks the view to close the panel's window (the panel comes back to the console).</summary>
    public event EventHandler<SimMedPanel>? PanelWindowCloseRequested;

    public IReadOnlyList<SimMedPanel> PopOutChoices => SimMedPanels.All;

    public bool IsPoppedOut(SimMedPanel panel) => _poppedOut.Contains(panel);

    public bool IsRunOut => IsPoppedOut(SimMedPanel.Run);
    public bool IsTreatOut => IsPoppedOut(SimMedPanel.Treat);
    public bool IsImagingOut => IsPoppedOut(SimMedPanel.Imaging);
    public bool IsAssessOut => IsPoppedOut(SimMedPanel.Assess);
    public bool IsPlanOut => IsPoppedOut(SimMedPanel.Plan);
    public bool IsRailOut => IsPoppedOut(SimMedPanel.Rail);
    public bool IsBayOut => IsPoppedOut(SimMedPanel.Bay);
    public bool IsScoreOut => IsPoppedOut(SimMedPanel.Score);

    // What the console shows: a workspace that is out leaves a placeholder in its place.
    public bool ShowRunHere => IsRun && !IsRunOut;
    public bool ShowTreatHere => IsTreat && !IsTreatOut;
    public bool ShowImagingHere => IsImaging && !IsImagingOut;
    public bool ShowAssessHere => IsAssess && !IsAssessOut;
    public bool ShowPlanHere => IsPlan && !IsPlanOut;
    public bool ShowRailHere => !IsRailOut;
    public bool ShowScoreHere => !IsScoreOut;
    public bool ShowBayHere => IsBayOpen && !IsBayOut;

    /// <summary>The workspace on screen is in its own window.</summary>
    public SimMedPanel? WorkspaceOut => Workspace switch
    {
        SimMedWorkspace.Run when IsRunOut => SimMedPanel.Run,
        SimMedWorkspace.Treat when IsTreatOut => SimMedPanel.Treat,
        SimMedWorkspace.Imaging when IsImagingOut => SimMedPanel.Imaging,
        SimMedWorkspace.Assess when IsAssessOut => SimMedPanel.Assess,
        SimMedWorkspace.Plan when IsPlanOut => SimMedPanel.Plan,
        _ => null,
    };

    public bool IsWorkspaceOut => WorkspaceOut is not null;

    public string WorkspaceOutText => WorkspaceOut is { } p ? $"{SimMedPanels.Name(p)} is in its own window." : string.Empty;

    /// <summary>How many panels are in their own windows, beside the header's pop-out button (empty for none).</summary>
    public string PoppedOutText => _poppedOut.Count == 0 ? string.Empty : _poppedOut.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);

    public bool HasPoppedOut => _poppedOut.Count > 0;

    /// <summary>Puts a panel in its own window, or brings its window to the front.</summary>
    [RelayCommand]
    private void PopOut(SimMedPanel panel)
    {
        if (IsDisposed) return;
        if (_poppedOut.Add(panel))
        {
            if (panel == SimMedPanel.Bay) IsBayOpen = false;
            PanelsChanged();
        }

        PanelWindowRequested?.Invoke(this, panel);
    }

    /// <summary>Closes the panel's window: the panel comes back to the console.</summary>
    [RelayCommand]
    private void BringBack(SimMedPanel panel)
    {
        if (!IsPoppedOut(panel)) return;
        PanelWindowCloseRequested?.Invoke(this, panel);
        PanelWindowClosed(panel);   // also when the view had no window open
    }

    /// <summary>Brings back the panel of the workspace on screen (the placeholder's button).</summary>
    [RelayCommand]
    private void BringBackWorkspace()
    {
        if (WorkspaceOut is { } panel) BringBack(panel);
    }

    /// <summary>Brings the window of the workspace on screen to the front.</summary>
    [RelayCommand]
    private void ShowWorkspaceWindow()
    {
        if (WorkspaceOut is { } panel) PanelWindowRequested?.Invoke(this, panel);
    }

    /// <summary>Called by the view when a panel's window has closed.</summary>
    public void PanelWindowClosed(SimMedPanel panel)
    {
        if (_poppedOut.Remove(panel)) PanelsChanged();
    }

    private void PanelsChanged()
    {
        foreach (var name in new[]
                 {
                     nameof(IsRunOut), nameof(IsTreatOut), nameof(IsImagingOut), nameof(IsAssessOut), nameof(IsPlanOut), nameof(IsRailOut), nameof(IsBayOut),
                     nameof(IsScoreOut), nameof(PoppedOutText), nameof(HasPoppedOut), nameof(PopOutMenuText)
                 })
            OnPropertyChanged(name);
        WorkspaceShownChanged();
        if (IsPlanOut) RefreshLiveReview();
    }

    /// <summary>The workspace, the bay or a pop-out changed: what the console shows follows.</summary>
    private void WorkspaceShownChanged()
    {
        foreach (var name in new[]
                 {
                     nameof(ShowRunHere), nameof(ShowTreatHere), nameof(ShowImagingHere), nameof(ShowAssessHere), nameof(ShowPlanHere), nameof(ShowRailHere),
                     nameof(ShowScoreHere), nameof(ShowBayHere), nameof(WorkspaceOut), nameof(IsWorkspaceOut), nameof(WorkspaceOutText)
                 })
            OnPropertyChanged(name);
        RefreshShownLists();
    }

    /// <summary>Treat or the Resus bay is on screen (here or in a window): the pump rows follow the clock (SMD-04).</summary>
    private bool ArePumpsOnScreen => Workspace == SimMedWorkspace.Treat || IsTreatOut || IsBayOpen || IsBayOut;

    /// <summary>Assess is on screen (here or in a window): its complication and comorbidity rows follow the clock (SMD-04).</summary>
    private bool IsAssessOnScreen => Workspace == SimMedWorkspace.Assess || IsAssessOut;

    /// <summary>
    /// Brings the rows that <see cref="TickOnScreen"/> leaves while hidden up to date as soon as their workspace shows, so
    /// a workspace never appears with old rows (SMD-04).
    /// </summary>
    private void RefreshShownLists()
    {
        if (IsDisposed) return;
        if (ArePumpsOnScreen) RefreshPumps();
        if (IsAssessOnScreen) RefreshAssessLists();
        if (IsPlanOnScreen) RefreshScheduledRows();
    }
}
