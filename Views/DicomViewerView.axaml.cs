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
    public DicomViewerView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnAnyPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ViewerFileDrop.Attach(this, () => Vm);
        // The expanded width follows the page's size; the mode change is handled in OnViewModelPropertyChanged.
        PageBody.SizeChanged += (_, _) => UpdateSidePanelWidth();
        // The status line takes the room right of the ribbon tabs: it follows the ribbon's size and its tabs.
        Ribbon.LayoutUpdated += (_, _) => UpdateStatusLineWidth();
    }

    private const double StatusLineMinWidth = 60;
    private const double StatusLineMaxWidth = 480;
    private const double StatusLineGap = 8;

    /// <summary>
    /// Limits the status line to the space between the last visible ribbon tab header and the hide-ribbon button, so it
    /// never covers or blocks a tab header; with less than 60 px left it is hidden. Its tooltip keeps the full text.
    /// </summary>
    internal void UpdateStatusLineWidth()
    {
        double tabsRight = 0;
        foreach (var tab in Ribbon.GetVisualDescendants().OfType<TabItem>())
        {
            if (!tab.IsVisible || tab.Bounds.Width <= 0) continue;
            if (tab.TranslatePoint(new Point(tab.Bounds.Width, 0), Ribbon) is { } p) tabsRight = Math.Max(tabsRight, p.X);
        }
        // The margin right of the line is the hide-ribbon button.
        var available = Ribbon.Bounds.Width - tabsRight - StatusLine.Margin.Right - StatusLineGap;
        var visible = available >= StatusLineMinWidth;
        var maxWidth = visible ? Math.Min(StatusLineMaxWidth, available) : StatusLineMaxWidth;
        if (StatusLine.IsVisible != visible) StatusLine.IsVisible = visible;
        if (Math.Abs(StatusLine.MaxWidth - maxWidth) > 0.5) StatusLine.MaxWidth = maxWidth;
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

    private DicomViewerViewModel? Vm => DataContext as DicomViewerViewModel;

    /// <summary>Any click on a pane (any button) makes it the active pane.</summary>
    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is { } vm && (e.Source as Avalonia.Visual)?.FindAncestorOfType<DicomImageCanvas>(includeSelf: true) is { Pane: { } pane })
            vm.ActivePane = pane;
    }

    /// <summary>
    /// Keyboard shortcuts for the active pane (the tool keys act on the viewer's tool, which every pane shares). Ignored while an input control has focus (typing a label, a ribbon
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
            case Key.T: vm.ShowImageText = !vm.ShowImageText; break;
            case Key.Escape: vm.Tool = ViewerTool.Pointer; break;
            case Key.Delete or Key.Back: pane.DeleteSelected(); break;
            case >= Key.D1 and <= Key.D6: pane.ApplyPreset(e.Key - Key.D0); break;
            case >= Key.NumPad1 and <= Key.NumPad6: pane.ApplyPreset(e.Key - Key.NumPad0); break;
            default:
                // A tool's own key (P, Z, D, A, E, R, F, L, X; see ViewerShortcuts.ToolKeys), never with Ctrl, Alt, Shift or Win.
                if (ViewerShortcuts.ToolFor(e.Key, e.KeyModifiers) is not { } tool) return;
                vm.Tool = tool;
                break;
        }
        e.Handled = true;
    }
}
