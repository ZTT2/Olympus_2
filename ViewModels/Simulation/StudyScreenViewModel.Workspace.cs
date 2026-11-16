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
    [NotifyPropertyChangedFor(nameof(Layout), nameof(WorkspaceLabel))]
    private WorkspaceViewModel _workspace;

    /// <summary>The workspace on screen.</summary>
    public SimulationLayout Layout => Workspace.Layout;

    // After the switch has moved the viewer into the new workspace view: changing its chrome while it still sat in the old view queued
    // the old view for layout, which kept it alive (the 20-switch WeakReference test).
    partial void OnWorkspaceChanged(WorkspaceViewModel value) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (!_disposed) ApplyViewerChrome();
    });

    /// <summary>
    /// The Ribbon console carries the viewer's ribbon tabs in its View tab (plan decision P10) and the Instrument console above the image
    /// (step 6.12d), so the viewer shows no ribbon of its own there and its side panel starts closed (the workspace's Measurements opens
    /// it); the other workspaces, placeholders until Phase 6B, keep the viewer's own chrome. The Instrument console starts the tabs
    /// minimised (plan §3.2, the image keeps its height; a tab opens them).
    /// </summary>
    private void ApplyViewerChrome()
    {
        var hosted = Layout is SimulationLayout.Ribbon or SimulationLayout.Instrument;
        Viewer.IsRibbonHostedOutside = hosted;
        if (hosted) Viewer.IsRibbonMinimised = Layout == SimulationLayout.Instrument;
    }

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
