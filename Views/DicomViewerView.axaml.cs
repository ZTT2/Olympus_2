using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DicomViewerView : UserControl
{
    /// <summary>The left press on a series row, kept until the pointer moves past the drag threshold (or is released).</summary>
    private PointerPressedEventArgs? _seriesPress;
    private Point _seriesPressAt;
    private ImportedSeriesItem? _seriesPressItem;

    public DicomViewerView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnAnyPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        SeriesList.AddHandler(PointerPressedEvent, OnSeriesPointerPressed, RoutingStrategies.Tunnel);
        SeriesList.AddHandler(PointerMovedEvent, OnSeriesPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        SeriesList.AddHandler(PointerReleasedEvent, OnSeriesPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        SeriesList.AddHandler(InputElement.PointerCaptureLostEvent, OnSeriesPointerEnded, RoutingStrategies.Direct);
        // The expanded width follows the page's size; the mode change is handled in OnViewModelPropertyChanged.
        PageBody.SizeChanged += (_, _) => UpdateSidePanelWidth();
    }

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
        FocusActivePane();
    }

    /// <summary>Deleting a custom window/level preset keeps the dropdown open.</summary>
    private void OnPresetDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && (sender as Control)?.DataContext is PresetChoice choice) vm.DeletePresetCommand.Execute(choice.Preset);
    }

    /// <summary>After a tool is chosen, the active pane takes focus, so arrows, the wheel and 1–6 work without another click.</summary>
    private void OnToolTapped(object? sender, TappedEventArgs e) => FocusActivePane();

    internal void FocusActivePane()
    {
        if (Vm is not { } vm) return;
        this.GetVisualDescendants().OfType<DicomImageCanvas>().FirstOrDefault(c => ReferenceEquals(c.Pane, vm.ActivePane))?.Focus();
    }

    private DicomViewerViewModel? _watchedVm;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_watchedVm is not null)
        {
            _watchedVm.PropertyChanged -= OnViewModelPropertyChanged;
            _watchedVm.SidePanelWindowRequested -= OnSidePanelWindowRequested;
            _watchedVm.SidePanelWindowCloseRequested -= OnSidePanelWindowCloseRequested;
            CloseSidePanelWindow();
        }
        _watchedVm = Vm;
        if (_watchedVm is not null)
        {
            _watchedVm.PropertyChanged += OnViewModelPropertyChanged;
            _watchedVm.SidePanelWindowRequested += OnSidePanelWindowRequested;
            _watchedVm.SidePanelWindowCloseRequested += OnSidePanelWindowCloseRequested;
        }
        UpdateSidePanelWidth();
    }

    // ------------------------------------------------------------------ side panel window

    /// <summary>The side panel window while the side panel is popped out.</summary>
    internal ViewerSidePanelWindow? SidePanelWindow { get; private set; }

    /// <summary>
    /// Moves the side panel (one control, so it leaves the page first) into a side panel window over the window that
    /// holds this page: the main window, or the hosting viewer window. The panes take the side column's space.
    /// </summary>
    private void OnSidePanelWindowRequested(object? sender, EventArgs e)
    {
        if (Vm is not { } vm || SidePanelWindow is not null) return;
        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            vm.SidePanelMode = SidePanelMode.Docked;
            return;
        }
        SidePanelHost.Child = null;
        SidePanelHost.IsVisible = false;
        var window = ViewerSidePanelWindow.Show(owner, vm, SidePanel);
        window.Closed += OnSidePanelWindowClosed;
        SidePanelWindow = window;
    }

    private void OnSidePanelWindowCloseRequested(object? sender, EventArgs e) => CloseSidePanelWindow();

    private void CloseSidePanelWindow() => SidePanelWindow?.Close();

    /// <summary>The side panel window closed (its X, Dock back, the page or its window closing): the side panel comes back.</summary>
    private void OnSidePanelWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not ViewerSidePanelWindow window) return;
        window.Closed -= OnSidePanelWindowClosed;
        window.SidePanel = null;
        if (ReferenceEquals(SidePanelWindow, window)) SidePanelWindow = null;
        SidePanelHost.Child = SidePanel;
        SidePanelHost.IsVisible = true;
        if (Vm is { SidePanelMode: SidePanelMode.PoppedOut } vm) vm.SidePanelMode = SidePanelMode.Docked;
        UpdateSidePanelWidth();
    }

    /// <summary>Leaving the page (navigation, or its window closing) closes the side panel window with it.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        CloseSidePanelWindow();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DicomViewerViewModel.SidePanelMode) or nameof(DicomViewerViewModel.IsSidePanelExpanded))
            UpdateSidePanelWidth();
    }

    /// <summary>
    /// Sets the side column's width: the docked width, or, when expanded, the width of the space that the panes and the
    /// side panel share (so the panes keep their minimum). Applied at once, not animated: each step would re-fit every pane.
    /// </summary>
    private void UpdateSidePanelWidth()
    {
        if (Vm is not { } vm) return;
        var width = vm.IsSidePanelExpanded
            ? SidePanelLayout.ExpandedWidth(PanesColumn.Bounds.Width + SidePanelHost.Bounds.Width)
            : SidePanelLayout.Docked;
        if (SidePanelHost.Width != width) SidePanelHost.Width = width;
    }

    /// <summary>
    /// A left press on a series row is remembered but not handled, so selection and double-click work as before. Once
    /// the pointer has moved past <see cref="DragThreshold"/>, the row starts a series drag onto a pane.
    /// </summary>
    private void OnSeriesPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearSeriesPress();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is not ImportedSeriesItem item) return;
        _seriesPress = e;
        _seriesPressAt = e.GetPosition(this);
        _seriesPressItem = item;
    }

    private async void OnSeriesPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_seriesPress is not { } press || _seriesPressItem is not { } item) return;
        if (!DragThreshold.Exceeded(_seriesPressAt, e.GetPosition(this))) return;
        ClearSeriesPress();
        await DragDrop.DoDragDropAsync(press, SeriesDrag.Create(item), DragDropEffects.Copy);
    }

    private void OnSeriesPointerEnded(object? sender, RoutedEventArgs e) => ClearSeriesPress();

    private void ClearSeriesPress()
    {
        _seriesPress = null;
        _seriesPressItem = null;
    }

    /// <summary>A series drag is left to the pane under the pointer; file drags are copied only when they carry files.</summary>
    private static void OnDragOver(object? sender, DragEventArgs e)
    {
        if (SeriesDrag.TryGet(e.DataTransfer) is not null) return;
        e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
    }

    /// <summary>Files or folders dropped anywhere on the page are imported; a series drop is handled by its pane.</summary>
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (Vm is not { } vm || SeriesDrag.TryGet(e.DataTransfer) is not null) return;
        if (e.DataTransfer.TryGetFiles() is not { Length: > 0 } items) return;
        e.Handled = true;
        await vm.ImportDroppedAsync(items.Select(i => i.TryGetLocalPath()).OfType<string>());
    }

    private DicomViewerViewModel? Vm => DataContext as DicomViewerViewModel;

    private void OnSeriesDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Vm?.SelectedSeries is { } item) Vm.OpenInPane(item);
    }

    /// <summary>Any click on a pane (any button) makes it the active pane.</summary>
    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is { } vm && (e.Source as Avalonia.Visual)?.FindAncestorOfType<DicomImageCanvas>(includeSelf: true) is { Pane: { } pane })
            vm.ActivePane = pane;
    }

    /// <summary>
    /// Keyboard shortcuts for the active pane. Ignored while an input control has focus (typing a label, a ribbon
    /// button's Space, arrows in the series list, on a ribbon or side panel tab, or in a W / L box); clicking a pane
    /// focuses it again.
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { } vm || e.Source is TextBox or Button or ListBoxItem or ComboBox or CheckBox or TabItem or NumericUpDown) return;
        var pane = vm.ActivePane;
        switch (e.Key)
        {
            case Key.Up: pane.Step(-1); break;
            case Key.Down: pane.Step(1); break;
            case Key.PageUp: pane.Step(-10); break;
            case Key.PageDown: pane.Step(10); break;
            case Key.Space: pane.ToggleCine(); break;
            case Key.Escape: vm.Tool = ViewerTool.Pointer; break;
            case Key.Delete or Key.Back: pane.DeleteSelected(); break;
            case >= Key.D1 and <= Key.D6: pane.ApplyPreset(e.Key - Key.D0); break;
            case >= Key.NumPad1 and <= Key.NumPad6: pane.ApplyPreset(e.Key - Key.NumPad0); break;
            default: return;
        }
        e.Handled = true;
    }
}
