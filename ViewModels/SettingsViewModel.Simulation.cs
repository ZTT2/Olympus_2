using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels;

/// <summary>A workspace in Settings › Simulation › Workspace.</summary>
public sealed record WorkspaceOption(SimulationLayout Layout)
{
    public string Label => SimulationLayouts.LabelOf(Layout);

    public string Description => SimulationLayouts.DescriptionOf(Layout);

    public override string ToString() => Label;
}

/// <summary>Settings › Simulation (physicists and administrators): the workspace a study opens in.</summary>
public partial class SettingsViewModel
{
    /// <summary>The Simulation panel shows for accounts that use the Simulation page (not client accounts).</summary>
    public bool CanUseSimulation => GlobalConfig.currentUser is { } user && user.AccessLevel != AccessLevels.Client;

    /// <summary>The four workspaces, in menu order.</summary>
    public IReadOnlyList<WorkspaceOption> WorkspaceOptions { get; } = SimulationLayouts.All.Select(l => new WorkspaceOption(l)).ToList();

    private bool _loadingWorkspace;

    /// <summary>The workspace studies open in (the same choice the study screen's Workspace menu saves). Saved at once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DefaultWorkspaceDescription))]
    private WorkspaceOption? _defaultWorkspace;

    public string DefaultWorkspaceDescription => DefaultWorkspace?.Description ?? string.Empty;

    /// <summary>Reads the signed-in account's workspace (called when the page opens).</summary>
    private void LoadSimulationSettings()
    {
        if (!CanUseSimulation) return;
        LoadSimulationStorage();
        LoadComputeSettings();
        _ = Loading.Run("the simulation settings", UserSimulationSettingsManager.Get, settings =>
        {
            _loadingWorkspace = true;
            DefaultWorkspace = WorkspaceOptions.FirstOrDefault(o => o.Layout == settings.Layout);
            _loadingWorkspace = false;
        });
    }

    partial void OnDefaultWorkspaceChanged(WorkspaceOption? value)
    {
        if (_loadingWorkspace || value is null) return;
        Try("Settings", () => UserSimulationSettingsManager.SetLayout(value.Layout), $"Studies open in the {value.Label}.",
            "The workspace could not be saved.");
    }
}
