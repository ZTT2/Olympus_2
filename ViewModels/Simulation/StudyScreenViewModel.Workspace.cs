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
