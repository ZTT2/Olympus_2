using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views.SimMed;

/// <summary>
/// The Imaging workspace (D184). The console and the Imaging pop-out window each have one of these views, but the page
/// has only one <see cref="DicomViewerView"/> (it subscribes to its view model in code-behind, so it is never made
/// twice, as on the Simulation study screen): whichever Imaging view is on screen takes it into its <c>ViewerSlot</c>,
/// taking it out of the other one first.
/// </summary>
public partial class SimMedImagingView : UserControl
{
    // The one viewer view of each Sim Med page (it goes with the page's view model).
    private static readonly ConditionalWeakTable<SimMedViewModel, DicomViewerView> Viewers = new();

    public SimMedImagingView()
    {
        InitializeComponent();
        ViewerToolsBar.PaneFocusRequested += (_, _) => ViewerView?.FocusActivePane();
    }

    /// <summary>The viewer view in this view's slot (null when the other Imaging view has it).</summary>
    internal DicomViewerView? ViewerView => ViewerSlot.Child as DicomViewerView;

    /// <summary>The one viewer view of <paramref name="vm"/>'s page.</summary>
    internal static DicomViewerView ViewerFor(SimMedViewModel vm) =>
        Viewers.GetValue(vm, v => new DicomViewerView { DataContext = v.ImagingViewer });

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        TakeViewer();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (ViewerView is { } viewer) viewer.MoveOutOf(ViewerSlot);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewerView is { } viewer && !ReferenceEquals(viewer.DataContext, (DataContext as SimMedViewModel)?.ImagingViewer))
            viewer.MoveOutOf(ViewerSlot);   // another page's viewer
        TakeViewer();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty) TakeViewer();
    }

    /// <summary>Puts the page's viewer view in this slot when this view is the Imaging view on screen.</summary>
    internal void TakeViewer()
    {
        if (!IsVisible || VisualRoot is null || DataContext is not SimMedViewModel { IsDisposed: false } vm) return;
        var viewer = ViewerFor(vm);
        if (ReferenceEquals(viewer.Parent, ViewerSlot)) return;
        if (viewer.Parent is Decorator other) viewer.MoveOutOf(other);
        ViewerSlot.Child = viewer;
        viewer.KeepSidePanelWindowOnDetach = false;
    }
}
