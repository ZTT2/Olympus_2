using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The DICOM Viewer's ribbon tabs (Home, Layout, Image) for a <see cref="DicomViewerViewModel"/>: one control used by the
/// viewer itself and by the Simulation Ribbon workspace's View tab, so the ribbon's markup exists once (step 6.4).
/// </summary>
public partial class ViewerRibbonTabs : UserControl
{
    public ViewerRibbonTabs()
    {
        InitializeComponent();
    }

    /// <summary>
    /// A tool or a preset was chosen: the host gives the active pane focus, so arrows, the wheel and 1–6 work without
    /// another click (the viewer's panes are not inside this control).
    /// </summary>
    public event EventHandler? PaneFocusRequested;

    private DicomViewerViewModel? Vm => DataContext as DicomViewerViewModel;

    /// <summary>Clicking a ribbon tab while the ribbon is hidden shows it again (also when the tab is already selected).</summary>
    private void OnRibbonTapped(object? sender, TappedEventArgs e)
    {
        if (Vm is { IsRibbonMinimised: true } vm && (e.Source as Visual)?.FindAncestorOfType<TabItem>(includeSelf: true) is not null)
            vm.IsRibbonMinimised = false;
    }

    /// <summary>Choosing a preset in the preset dropdown applies it, closes the dropdown and gives the active pane focus.</summary>
    private void OnPresetChosen(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || (sender as Control)?.DataContext is not PresetChoice choice) return;
        vm.ApplyPresetCommand.Execute(choice.Preset);
        PresetButton.Flyout?.Hide();
        PaneFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Deleting a custom window/level preset keeps the dropdown open.</summary>
    private void OnPresetDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && (sender as Control)?.DataContext is PresetChoice choice) vm.DeletePresetCommand.Execute(choice.Preset);
    }

    /// <summary>After a tool is chosen, the active pane takes focus.</summary>
    private void OnToolTapped(object? sender, TappedEventArgs e) => PaneFocusRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Lets <c>FindControl</c> on <paramref name="host"/> also find the names inside the ribbon tabs (Ribbon, ToolList,
    /// PresetButton): a UserControl has its own name scope, and the viewer's callers and tests look these up on the
    /// viewer. Avalonia's name scopes can't be chained and a completed one takes no new names, so the host gets a new
    /// scope holding every named control of its logical tree (where a name repeats, the first found is kept). Call after
    /// InitializeComponent.
    /// </summary>
    internal static void ShareNames(Control host)
    {
        var scope = new NameScope();
        foreach (var control in new[] { host }.Concat(host.GetLogicalDescendants().OfType<Control>()))
            if (!string.IsNullOrEmpty(control.Name) && scope.Find(control.Name) is null)
                scope.Register(control.Name, control);
        scope.Complete();
        NameScope.SetNameScope(host, scope);
    }
}
