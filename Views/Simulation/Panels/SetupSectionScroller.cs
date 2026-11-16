using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// Scrolls a Set-up block into view when a recipe part or a button asks for its section
/// (<see cref="StudyScreenViewModel.RequestedSetupSection"/>), for the Set-up panel and the Instrument console (T4: one copy). The blocks
/// carry the Set-up panel's names (<see cref="StudyScreenViewModel.SetupSectionControlName"/>). It follows the study only while its owner is
/// on screen, so a workspace view that was switched away is not kept alive by the study (the 20-switch WeakReference test).
/// </summary>
internal sealed class SetupSectionScroller
{
    private readonly Control _owner;
    private StudyScreenViewModel? _vm;

    public SetupSectionScroller(Control owner)
    {
        _owner = owner;
        owner.AttachedToVisualTree += (_, _) =>
        {
            Watch(owner.DataContext as StudyScreenViewModel);
            if (_vm?.RequestedSetupSection is { } section) Post(section);
        };
        owner.DetachedFromVisualTree += (_, _) => Watch(null);
        owner.DataContextChanged += (_, _) => Watch(owner.IsAttachedToVisualTree() ? owner.DataContext as StudyScreenViewModel : null);
    }

    /// <summary>Scrolls the block a recipe part names into view; true when the block exists.</summary>
    public bool ShowSection(string section)
    {
        if (_owner.FindControl<Control>(StudyScreenViewModel.SetupSectionControlName(section)) is not { } control) return false;
        control.BringIntoView();
        return true;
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
        if (e.PropertyName == nameof(StudyScreenViewModel.RequestedSetupSection) && _vm?.RequestedSetupSection is { } section) Post(section);
    }

    // After a tab switch or the drawer giving the column back has laid the owner out.
    private void Post(string section) => Dispatcher.UIThread.Post(() => ShowSection(section), DispatcherPriority.Background);
}
