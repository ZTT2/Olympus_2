using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// The whole Set-up of a study: the read-only note, the six sections, the estimate and Preview Image (steps 6.5a-6.5b). A recipe part or
/// a ribbon button asks for a section (<see cref="StudyScreenViewModel.RequestedSetupSection"/>): the panel scrolls it into view (the
/// sections are always open, so there is nothing to expand).
/// </summary>
public partial class SetupPanel : UserControl
{
    private StudyScreenViewModel? _vm;

    public SetupPanel() => InitializeComponent();

    // Subscribed only while on screen: a workspace view that was switched away (or a tab not shown) must not be kept alive by the
    // study screen's view model (the 20-switch WeakReference test).
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(DataContext as StudyScreenViewModel);
        if (_vm?.RequestedSetupSection is { } section) Dispatcher.UIThread.Post(() => ShowSection(section), DispatcherPriority.Background);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Watch(this.IsAttachedToVisualTree() ? DataContext as StudyScreenViewModel : null);
    }

    private void Watch(StudyScreenViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelPropertyChanged;
        _vm = vm;
        if (_vm is not null) _vm.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StudyScreenViewModel.RequestedSetupSection) || _vm?.RequestedSetupSection is not { } section) return;
        // After the tab switch has laid the panel out.
        Dispatcher.UIThread.Post(() => ShowSection(section), DispatcherPriority.Background);
    }

    /// <summary>Scrolls the section a recipe part names into view; true when the section exists.</summary>
    internal bool ShowSection(string section)
    {
        if (this.FindControl<Control>(StudyScreenViewModel.SetupSectionControlName(section)) is not { } control) return false;
        control.BringIntoView();
        return true;
    }
}
