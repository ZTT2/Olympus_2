using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// The Instrument console's Set-up column (step 6.12d): readout steppers and the shared sections, bound to the study's own Set-up. A
/// recipe part or a button that asks for a section (<see cref="StudyScreenViewModel.RequestedSetupSection"/>) scrolls it into view, as
/// in the Set-up panel; the blocks keep that panel's names (<see cref="StudyScreenViewModel.SetupSectionControlName"/>).
/// </summary>
public partial class InstrumentConsole : UserControl
{
    private StudyScreenViewModel? _vm;

    public InstrumentConsole() => InitializeComponent();

    // Subscribed only while on screen, so a workspace view that was switched away is not kept alive (the 20-switch WeakReference test).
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
        // After the drawer has given the column back to the console and it has been laid out.
        Dispatcher.UIThread.Post(() => ShowSection(section), DispatcherPriority.Background);
    }

    /// <summary>Scrolls the block a recipe part names into view; true when the block exists.</summary>
    internal bool ShowSection(string section)
    {
        if (this.FindControl<Control>(StudyScreenViewModel.SetupSectionControlName(section)) is not { } control) return false;
        control.BringIntoView();
        return true;
    }
}
