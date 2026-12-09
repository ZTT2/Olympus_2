using Avalonia;
using Avalonia.Controls;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Views.SimMed;

/// <summary>
/// One workspace of the Sim Med console (SMD-04): the workspace's view is built the first time the host is shown on a
/// page with its view model, and kept from then on (hidden, not rebuilt, when another workspace is on screen), so the
/// page opens with only the workspace on screen built and a workspace keeps its scroll and its one viewer (Imaging) when
/// the instructor comes back to it.
/// </summary>
public sealed class SimMedWorkspaceHost : Decorator
{
    public static readonly StyledProperty<SimMedWorkspace> WorkspaceProperty =
        AvaloniaProperty.Register<SimMedWorkspaceHost, SimMedWorkspace>(nameof(Workspace));

    /// <summary>The workspace this host shows.</summary>
    public SimMedWorkspace Workspace
    {
        get => GetValue(WorkspaceProperty);
        set => SetValue(WorkspaceProperty, value);
    }

    /// <summary>True once the workspace's view is built.</summary>
    public bool IsBuilt => Child is not null;

    /// <summary>The view a workspace shows: the same views as the pop-out windows.</summary>
    internal static Control ViewFor(SimMedWorkspace workspace) => workspace switch
    {
        SimMedWorkspace.Prepare => new SimMedPrepareView(),
        SimMedWorkspace.Run => new SimMedRunView(),
        SimMedWorkspace.Treat => new SimMedTreatView(),
        SimMedWorkspace.Imaging => new SimMedImagingView(),
        SimMedWorkspace.Assess => new SimMedAssessView(),
        _ => new SimMedPlanView(),
    };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        BuildWhenShown();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty || change.Property == DataContextProperty) BuildWhenShown();
        // The Imaging view takes the page's one viewer back when its host shows again (the Imaging window closed): its own
        // IsVisible does not change when the host's does.
        if (change.Property == IsVisibleProperty && IsVisible && Child is SimMedImagingView imaging) imaging.TakeViewer();
    }

    /// <summary>Builds the view once the host is on screen with a page's view model; never before, never twice.</summary>
    private void BuildWhenShown()
    {
        if (Child is not null || !IsVisible || VisualRoot is null || DataContext is null) return;
        Child = ViewFor(Workspace);
    }
}
