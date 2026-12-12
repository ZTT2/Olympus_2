using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views.SimMed;

namespace Olympus_2.Views;

/// <summary>
/// The Sim Med page (instructor console). Opens the patient monitor window when the page appears, brings it back on
/// Show Monitor, and closes it when the page leaves the screen or is disposed (architecture D37). Opens, places and closes
/// the pop-out panel windows (D153): a panel goes full screen on a free screen (or the one it was on last time), and the
/// panels that were out when the page closed come back with it (the installation's display settings remember them).
/// </summary>
public partial class SimMedView : UserControl
{
    private SimMedViewModel? _watchedVm;

    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Stopwatch _stopwatch = new();

    public SimMedView()
    {
        InitializeComponent();
        _clock.Tick += OnClockTick;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    /// <summary>Ctrl+L puts the caret in the order bar (SMD-02).</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || !FocusOrder.Matches(e.Key, e.KeyModifiers)) return;
        OrderBox.Focus();
        OrderBox.SelectAll();
        e.Handled = true;
    }

    /// <summary>The order bar's key, as the shortcut list shows it.</summary>
    internal static readonly KeyboardShortcut FocusOrder = KeyboardShortcuts.Map.First(s => s.Area == KeyboardShortcuts.SimMed && s.Keys.Contains("Ctrl+L"));

    /// <summary>The patient monitor window while it is open.</summary>
    internal PatientMonitorWindow? MonitorWindow { get; private set; }

    private SimMedViewModel? Vm => DataContext as SimMedViewModel;

    /// <summary>
    /// Below this page width (logical px) the header's secondary buttons show their icons only (the Compact class), so the title,
    /// the lead and the Primary stay on the page. A laptop at 150 % (page about 1,700 wide) keeps the labels.
    /// </summary>
    internal const double CompactBelowWidth = 1500;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        HeaderActions.Classes.Set("Compact", e.NewSize.Width > 0 && e.NewSize.Width < CompactBelowWidth);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (!ReferenceEquals(_watchedVm, Vm)) MonitorWindow?.Close();   // the window shows the old page's patient
        if (_watchedVm is not null)
        {
            _watchedVm.MonitorWindowRequested -= OnMonitorWindowRequested;
            _watchedVm.MonitorWindowCloseRequested -= OnMonitorWindowCloseRequested;
            _watchedVm.PanelWindowRequested -= OnPanelWindowRequested;
            _watchedVm.PanelWindowCloseRequested -= OnPanelWindowCloseRequested;
            CloseAllPanels(remember: true);
        }
        _watchedVm = Vm;
        if (_watchedVm is not null) _watchedVm.MonitorRegion = MonitorScreenRegion;   // SMD.17: what a session recording shows
        if (_watchedVm is not null)
        {
            _watchedVm.MonitorWindowRequested += OnMonitorWindowRequested;
            _watchedVm.MonitorWindowCloseRequested += OnMonitorWindowCloseRequested;
            _watchedVm.PanelWindowRequested += OnPanelWindowRequested;
            _watchedVm.PanelWindowCloseRequested += OnPanelWindowCloseRequested;
        }
        if (VisualRoot is not null)
        {
            OpenMonitorWindow(activate: false);   // shown before its view model arrived
            RestorePanels();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _stopwatch.Restart();
        _clock.Start();
        OpenMonitorWindow(activate: false);   // the monitor is the point of the page: it opens with it
        RestorePanels();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _clock.Stop();
        CloseAllPanels(remember: true);
        MonitorWindow?.Close();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Runs the patient on while the monitor window is closed (the window runs it once per frame while it is open), so a
    /// transition still completes, and brings the console up to date with the patient (<see cref="SimMedViewModel.TickOnScreen"/>).
    /// </summary>
    private void OnClockTick(object? sender, EventArgs e)
    {
        var elapsed = _stopwatch.Elapsed.TotalSeconds;
        _stopwatch.Restart();
        if (Vm is not { IsDisposed: false } vm) return;
        if (MonitorWindow is null) vm.Monitor.Advance(elapsed);
        vm.TickOnScreen();   // rows of hidden workspaces wait until they show (SMD-04)
    }

    private void OnMonitorWindowRequested(object? sender, EventArgs e)
    {
        if (MonitorWindow is { } open) open.Activate();
        else OpenMonitorWindow(activate: true);
    }

    /// <summary>SMD.17: the monitor window's client area on the screen, in screen pixels; null while it is closed.</summary>
    private Services.Recording.ScreenRegion? MonitorScreenRegion()
    {
        if (MonitorWindow is not { } window) return null;
        var topLeft = window.PointToScreen(new Point(0, 0));
        var scaling = window.RenderScaling;
        return new Services.Recording.ScreenRegion(topLeft.X, topLeft.Y,
            (int)Math.Round(window.ClientSize.Width * scaling), (int)Math.Round(window.ClientSize.Height * scaling));
    }

    private void OnMonitorWindowCloseRequested(object? sender, EventArgs e) => MonitorWindow?.Close();

    private void OpenMonitorWindow(bool activate)
    {
        if (MonitorWindow is not null || Vm is not { IsDisposed: false } vm) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var window = PatientMonitorWindow.Show(owner, vm, activate);
        window.Closed += OnMonitorWindowClosed;
        window.PropertyChanged += OnMonitorWindowPropertyChanged;
        MonitorWindow = window;
        vm.IsMonitorOpen = true;
        vm.IsMonitorFullScreen = window.IsFullScreen;
    }

    private void OnMonitorWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty && sender is PatientMonitorWindow window && Vm is { IsDisposed: false } vm)
            vm.IsMonitorFullScreen = window.IsFullScreen;
    }

    private void OnMonitorWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not PatientMonitorWindow window) return;
        window.Closed -= OnMonitorWindowClosed;
        window.PropertyChanged -= OnMonitorWindowPropertyChanged;
        if (ReferenceEquals(MonitorWindow, window)) MonitorWindow = null;
        if (Vm is { IsDisposed: false } vm) vm.IsMonitorOpen = false;
    }

    // ------------------------------------------------------------------ pop-out panels (D153)

    private readonly Dictionary<SimMedPanel, SimMedPanelWindow> _panelWindows = [];

    /// <summary>The pop-out panel windows that are open.</summary>
    internal IReadOnlyDictionary<SimMedPanel, SimMedPanelWindow> PanelWindows => _panelWindows;

    // True while the page closes its windows itself: they stay remembered, to come back with the page.
    private bool _closingForPage;

    private void OnPanelWindowRequested(object? sender, SimMedPanel panel)
    {
        if (_panelWindows.TryGetValue(panel, out var open)) open.Activate();
        else OpenPanel(panel);
    }

    private void OnPanelWindowCloseRequested(object? sender, SimMedPanel panel)
    {
        if (_panelWindows.TryGetValue(panel, out var open)) open.Close();
    }

    private void OpenPanel(SimMedPanel panel)
    {
        if (_panelWindows.ContainsKey(panel) || Vm is not { IsDisposed: false } vm) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var screens = owner.Screens.All.Select(s => s.Bounds).ToList();
        var taken = new List<PixelRect>();
        if (owner.Screens.ScreenFromWindow(owner) is { } own) taken.Add(own.Bounds);
        if (MonitorWindow is { } monitor && monitor.Screens.ScreenFromWindow(monitor) is { } ms) taken.Add(ms.Bounds);
        foreach (var w in _panelWindows.Values)
            if (w.Screens.ScreenFromWindow(w) is { } ps) taken.Add(ps.Bounds);
        var remembered = UiScaleService.Settings.SimMedPanels.FirstOrDefault(p => p.Panel == panel);
        var screen = SimMedPanelWindow.ChooseScreen(screens, taken, remembered is null ? null : new PixelPoint(remembered.ScreenX, remembered.ScreenY));
        var window = SimMedPanelWindow.Show(owner, vm, panel, screen, fullScreen: remembered?.FullScreen ?? true, cascade: _panelWindows.Count);
        window.Closing += OnPanelWindowClosing;
        window.Closed += OnPanelWindowClosed;
        _panelWindows[panel] = window;
        Remember(window, fullScreen: screen is not null && (remembered?.FullScreen ?? true));
    }

    /// <summary>Opens the panels that were out when the page last closed.</summary>
    private void RestorePanels()
    {
        if (Vm is not { IsDisposed: false } vm) return;
        foreach (var placement in UiScaleService.Settings.SimMedPanels.ToList())
            if (!vm.IsPoppedOut(placement.Panel)) vm.PopOutCommand.Execute(placement.Panel);
    }

    private void CloseAllPanels(bool remember)
    {
        _closingForPage = remember;
        try
        {
            foreach (var window in _panelWindows.Values.ToList()) window.Close();
        }
        finally
        {
            _closingForPage = false;
        }
    }

    private void OnPanelWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (sender is SimMedPanelWindow window && _closingForPage) Remember(window, window.IsFullScreen);
    }

    private void OnPanelWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not SimMedPanelWindow window) return;
        window.Closing -= OnPanelWindowClosing;
        window.Closed -= OnPanelWindowClosed;
        if (_panelWindows.TryGetValue(window.Panel, out var known) && ReferenceEquals(known, window)) _panelWindows.Remove(window.Panel);
        // Closed by the instructor: the panel is back in the console for good. Closed with the page: it comes back with it.
        if (!_closingForPage) Forget(window.Panel);
        Vm?.PanelWindowClosed(window.Panel);
    }

    /// <summary>Records which screen the window is on and whether it fills it, and saves the display settings.</summary>
    private static void Remember(SimMedPanelWindow window, bool fullScreen)
    {
        var screen = window.Screens.ScreenFromWindow(window)?.Bounds;
        var placements = UiScaleService.Settings.SimMedPanels;
        placements.RemoveAll(p => p.Panel == window.Panel);
        placements.Add(new SimMedPanelPlacement(window.Panel, screen?.X ?? 0, screen?.Y ?? 0, fullScreen));
        UiScaleService.Save();
    }

    private static void Forget(SimMedPanel panel)
    {
        if (UiScaleService.Settings.SimMedPanels.RemoveAll(p => p.Panel == panel) > 0) UiScaleService.Save();
    }
}
