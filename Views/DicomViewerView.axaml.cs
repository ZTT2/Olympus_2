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
        ViewerRibbonTabs.ShareNames(this);
        // After the names are shared: the side panel's own names stay out of this view's name scope (it would keep a replaced panel).
        SidePanel = new ViewerSidePanelView();
        SidePanelHost.Child = SidePanel;
        RibbonTabs.PaneFocusRequested += (_, _) => FocusActivePane();
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnKeyUp, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnAnyPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ViewerFileDrop.Attach(this, () => Vm);
        // The expanded width follows the page's size; the mode change is handled in OnViewModelPropertyChanged.
        PageBody.SizeChanged += (_, _) => UpdateSidePanelWidth();
    }

    internal void FocusActivePane()
    {
        if (Vm is not { } vm) return;
        this.GetVisualDescendants().OfType<DicomImageCanvas>().FirstOrDefault(c => ReferenceEquals(c.Pane, vm.ActivePane))?.Focus();
    }

    private DicomViewerViewModel? _watchedVm;

    /// <summary>The side panel (Series, Measurements, Header, Profile): in the side column, or in the side panel window when popped out.</summary>
    internal ViewerSidePanelView SidePanel { get; private set; }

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
        UpdateSidePanelVisibility();
        UpdateSidePanelWidth();
    }

    /// <summary>
    /// The side column shows the side panel when it is docked here and the chrome has one; while the Save series sheet is open the
    /// sheet takes the column instead (DCM-03).
    /// </summary>
    private void UpdateSidePanelVisibility() =>
        SidePanelHost.IsVisible = SidePanelWindow is null && (Vm?.ShowsSidePanel ?? true) && Vm?.IsSaveSheetOpen != true;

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
        UpdateSidePanelVisibility();
        if (Vm is { SidePanelMode: SidePanelMode.PoppedOut } vm) vm.SidePanelMode = SidePanelMode.Docked;
        UpdateSidePanelWidth();
    }

    /// <summary>
    /// True while a host moves this view from one parent to another (the Simulation study screen switching workspaces):
    /// the detach that comes with the move keeps the side panel window open.
    /// </summary>
    internal bool KeepSidePanelWindowOnDetach { get; set; }

    /// <summary>
    /// Takes the view out of <paramref name="slot"/> for a move to another parent (the Simulation study screen's workspace switch),
    /// keeping the side panel window open. A side panel hidden while the view sat in the slot (Measurements opened and closed in a
    /// workspace) is replaced by a fresh one: a hidden visual's borders keep the composition visuals they last drew with, whose parents
    /// run up to the slot, until the panel is shown again, so the old side panel would keep the slot's view alive (found with a
    /// reference walk in the Measurements leak test). The selected tab lives on the view model, so the fresh panel opens on it. The panel is made
    /// in code (no name in the markup's name scope, which would keep the old one).
    /// </summary>
    internal void MoveOutOf(Decorator slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        KeepSidePanelWindowOnDetach = true;
        slot.Child = null;
        if (SidePanelHost.IsVisible || SidePanelWindow is not null) return;
        SidePanelHost.Child = null;
        var fresh = new ViewerSidePanelView();
        SidePanel = fresh;
        SidePanelHost.Child = fresh;
    }

    /// <summary>Leaving the page (navigation, or its window closing) closes the side panel window with it, unless the view is only being moved.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (!KeepSidePanelWindowOnDetach) CloseSidePanelWindow();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DicomViewerViewModel.SidePanelMode) or nameof(DicomViewerViewModel.IsSidePanelExpanded))
            UpdateSidePanelWidth();
        // A host that carries the ribbon opens and closes the side panel (the Simulation Ribbon console's View tab).
        if (e.PropertyName is nameof(DicomViewerViewModel.ShowsSidePanel) or nameof(DicomViewerViewModel.IsSaveSheetOpen) && SidePanelWindow is null)
            UpdateSidePanelVisibility();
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

    /// <summary>
    /// Any click on one of the viewer's own panes (any button) makes it the active pane. A canvas in a dialog shown
    /// inside the viewer (the black-out editor of Save series) has a pane of its own and is left alone.
    /// </summary>
    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is not { } vm || PageViewHelpers.IsInsideHostedDialog(e.Source, this)) return;
        if ((e.Source as Visual)?.FindAncestorOfType<DicomImageCanvas>(includeSelf: true) is { Pane: { } pane } && vm.Panes.Contains(pane))
            vm.ActivePane = pane;
    }

    /// <summary>
    /// True when the viewer leaves a key alone: it comes from a hosted dialog, or an input control has focus (typing a
    /// label, a ribbon button's Space, arrows in the series list, on a ribbon or side panel tab, or in a W / L box).
    /// </summary>
    private bool LeavesKeyAlone(object? source) =>
        PageViewHelpers.IsInsideHostedDialog(source, this) || source is TextBox or Button or ListBoxItem or ListBox or ComboBox or CheckBox or TabItem or NumericUpDown;

    /// <summary>
    /// Keyboard shortcuts for the active pane (the tool keys act on the viewer's tool, which every pane shares). Every pane
    /// shortcut is a plain key (0 Reset view, K Key image, B Set as baseline among them); with Ctrl, Alt, Shift or Win held only the
    /// page keys run (<see cref="RunsPageKey"/>) and every other key passes through (Ctrl+1/2/3 to a hosting page's tabs, Ctrl+arrows,
    /// Ctrl+Space). Ignored as <see cref="LeavesKeyAlone"/> says; clicking a pane focuses it again.
    /// </summary>
    /// <summary>Releasing M hides the loupe (DCM.10).</summary>
    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.M && Vm is { IsLoupeShown: true } vm) vm.IsLoupeShown = false;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.KeyModifiers != KeyModifiers.None)
        {
            if (RunsPageKey(vm, e)) e.Handled = true;
            return;
        }
        if (LeavesKeyAlone(e.Source)) return;
        var pane = vm.ActivePane;
        switch (e.Key)
        {
            case Key.Up: pane.Step(-1); break;
            case Key.Down: pane.Step(1); break;
            case Key.PageUp: pane.Step(-10); break;
            case Key.PageDown: pane.Step(10); break;
            case Key.Space: pane.ToggleCine(); break;
            case Key.M: vm.IsLoupeShown = true; break;   // held: the loupe (DCM.10); released in OnKeyUp
            case Key.T: vm.ShowImageText = !vm.ShowImageText; break;
            case Key.Escape: vm.Tool = ViewerTool.Pointer; break;
            case Key.Delete or Key.Back: pane.DeleteSelected(); break;
            case >= Key.D1 and <= Key.D6: pane.ApplyPreset(e.Key - Key.D0); break;
            case >= Key.NumPad1 and <= Key.NumPad6: pane.ApplyPreset(e.Key - Key.NumPad0); break;
            case Key.D0 or Key.NumPad0: vm.ResetViewCommand.Execute(null); break;
            case Key.K when vm.CanEdit && pane.HasSavedSeries: vm.MarkAsKeyImageCommand.Execute(null); break;
            case Key.B when vm.CanEdit && pane.HasSavedSeries: vm.MarkAsBaselineCommand.Execute(null); break;
            default:
                // A tool's own key (P, Z, D, A, E, R, F, L, X, N; see ViewerShortcuts.ToolKeys).
                if (ViewerShortcuts.ToolFor(e.Key, e.KeyModifiers) is not { } tool) return;
                vm.Tool = tool;
                break;
        }
        e.Handled = true;
    }

    /// <summary>
    /// The page's Ctrl keys (KeyMap: Import Ctrl+O, Save series Ctrl+S, Export PNG Ctrl+E). Left alone inside a hosted dialog and while the
    /// Save series sheet is open (its own Ctrl+S saves the sheet). Import and Save series work only where their buttons are (the page,
    /// not a viewer window). True when a key ran.
    /// </summary>
    private bool RunsPageKey(DicomViewerViewModel vm, KeyEventArgs e)
    {
        if (PageViewHelpers.IsInsideHostedDialog(e.Source, this) || vm.IsSaveSheetOpen || !vm.ShowsRibbon) return false;
        if (KeyMap.ViewerExportPng.Matches(e.Key, e.KeyModifiers)) return Run(vm.ExportPngCommand);
        if (vm.IsHosted) return false;
        if (KeyMap.ViewerImport.Matches(e.Key, e.KeyModifiers)) return Run(vm.ImportFilesCommand);
        if (KeyMap.ViewerSaveSeries.Matches(e.Key, e.KeyModifiers)) return Run(vm.SaveToUnitCommand);
        return false;

        static bool Run(System.Windows.Input.ICommand command)
        {
            if (command.CanExecute(null)) command.Execute(null);
            return true;
        }
    }
}
