using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Olympus_2.Models.Simulation;

using Olympus_2.ViewModels.Simulation.Workspaces;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>One row of the Workspace menu: a workspace, its line drawing, name and description, and whether it is on screen.</summary>
public sealed partial class WorkspaceChoice(SimulationLayout layout, bool isCurrent, IRelayCommand<SimulationLayout> command) : ObservableObject
{
    public SimulationLayout Layout { get; } = layout;

    /// <summary>The study screen's <c>SwitchWorkspaceCommand</c> (the row passes its <see cref="Layout"/>).</summary>
    public IRelayCommand<SimulationLayout> Command { get; } = command;

    public string Label => SimulationLayouts.LabelOf(Layout);

    public string Description => SimulationLayouts.DescriptionOf(Layout);

    [ObservableProperty] private bool _isCurrent = isCurrent;
}

public sealed partial class StudyScreenViewModel
{
    /// <summary>The first-run hint anchored to the Workspace menu (plan §3.0).</summary>
    public const string LayoutHintText = "Four workspaces — pick the one that suits you";

    private UserSimulationSettings _settings;

    /// <summary>
    /// The workspace on screen (a wrapper view model per arrangement; the WorkspaceSlot shows its view, and the one viewer is
    /// moved into that view's ViewerSlot). Starts as the account's saved workspace.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Layout), nameof(WorkspaceLabel), nameof(ShowsHeaderNotes))]
    private WorkspaceViewModel _workspace;

    /// <summary>The workspace on screen.</summary>
    public SimulationLayout Layout => Workspace.Layout;

    // The chrome follows the new workspace once its view is in place (a posted call: it runs before the next frame is drawn).
    partial void OnWorkspaceChanged(WorkspaceViewModel value) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (!_disposed) ApplyViewerChrome();
    });

    /// <summary>
    /// The one place the viewer's chrome follows the workspace (T5): a workspace that hosts the viewer's ribbon tabs in its own layout
    /// (<see cref="WorkspaceViewModel.HostsViewerRibbon"/>: all four built workspaces) hides the viewer's own ribbon, and the viewer's
    /// side panel starts closed (the workspace's Measurements opens it); the tool groups start hidden where the workspace says so.
    /// Called once when the screen is made (before the viewer's view exists, so the viewer's own ribbon is hidden before it is ever drawn)
    /// and after each switch. The view no longer calls it between two workspace views (review finding 5 of 6B): that guarded against
    /// hiding the viewer's ribbon inside a view (a hidden visual keeps its stale composition parent), which can't happen now that every
    /// workspace hosts the ribbon from the start; a later minimise changes only never-drawn visuals of the viewer and the new view's own
    /// tool row (LayoutParityTests.The_viewer_chrome_follows_every_switch_drawn_and_no_view_outlives_it). Setting a value the viewer
    /// already has changes nothing.
    /// </summary>
    internal void ApplyViewerChrome()
    {
        var hosted = Workspace.HostsViewerRibbon;
        Viewer.IsRibbonHostedOutside = hosted;
        if (hosted) Viewer.IsRibbonMinimised = Workspace.StartsViewerRibbonMinimised;
    }

    /// <summary>
    /// The header's Notes box: shown for a study that exists, unless the workspace edits the notes itself (the Notebook's §7, T6) or
    /// Focus Image gives the image the room (6.10c).
    /// </summary>
    public bool ShowsHeaderNotes => !IsMissing && Workspace.ShowsHeaderNotes && !IsFocusImage;

    /// <summary>The Workspace menu button's text: the name of the workspace on screen.</summary>
    public string WorkspaceLabel => Workspace.Label;

    /// <summary>The Workspace menu's rows, in menu order.</summary>
    public IReadOnlyList<WorkspaceChoice> WorkspaceChoices { get; }

    /// <summary>The one-time hint "Four workspaces — pick the one that suits you", until it is dismissed or the menu is opened.</summary>
    [ObservableProperty] private bool _showLayoutHint;

    /// <summary>
    /// A Workspace menu row was chosen: the workspace changes at once (no reload: every state stays here) and is saved for the
    /// signed-in account. A failed save keeps the switch and says so.
    /// </summary>
    [RelayCommand]
    private void SwitchWorkspace(SimulationLayout layout)
    {
        DismissLayoutHint();
        if (layout == Layout) return;
        Workspace = WorkspaceViewModel.For(layout, this);
        foreach (var choice in WorkspaceChoices) choice.IsCurrent = choice.Layout == layout;
        _settings = _settings with { Layout = layout };
        var saved = _settings;
        Try("Workspace", () => UserSimulationSettingsManager.Save(saved), failure: "The workspace changed but could not be saved for next time.");
    }

    /// <summary>The hint's Dismiss (also when the Workspace menu opens): it is not shown again for this account.</summary>
    [RelayCommand]
    private void DismissLayoutHint()
    {
        if (!ShowLayoutHint) return;
        ShowLayoutHint = false;
        _settings = _settings with { LayoutHintSeen = true };
        var saved = _settings;
        Try("Workspace", () => UserSimulationSettingsManager.Save(saved));
    }
}
