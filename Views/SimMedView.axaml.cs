using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Sim Med page (instructor console). Opens the patient monitor window when the page appears, brings it back on
/// Show Monitor, and closes it when the page leaves the screen or is disposed (architecture D37).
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
    }

    /// <summary>The patient monitor window while it is open.</summary>
    internal PatientMonitorWindow? MonitorWindow { get; private set; }

    private SimMedViewModel? Vm => DataContext as SimMedViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (!ReferenceEquals(_watchedVm, Vm)) MonitorWindow?.Close();   // the window shows the old page's patient
        if (_watchedVm is not null)
        {
            _watchedVm.MonitorWindowRequested -= OnMonitorWindowRequested;
            _watchedVm.MonitorWindowCloseRequested -= OnMonitorWindowCloseRequested;
        }
        _watchedVm = Vm;
        if (_watchedVm is not null)
        {
            _watchedVm.MonitorWindowRequested += OnMonitorWindowRequested;
            _watchedVm.MonitorWindowCloseRequested += OnMonitorWindowCloseRequested;
        }
        if (VisualRoot is not null) OpenMonitorWindow(activate: false);   // shown before its view model arrived
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _stopwatch.Restart();
        _clock.Start();
        OpenMonitorWindow(activate: false);   // the monitor is the point of the page: it opens with it
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _clock.Stop();
        MonitorWindow?.Close();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Runs the patient on while the monitor window is closed (the window runs it once per frame while it is open), so a
    /// transition still completes, and brings the console up to date with the patient (<see cref="SimMedViewModel.Tick"/>).
    /// </summary>
    private void OnClockTick(object? sender, EventArgs e)
    {
        var elapsed = _stopwatch.Elapsed.TotalSeconds;
        _stopwatch.Restart();
        if (Vm is not { IsDisposed: false } vm) return;
        if (MonitorWindow is null) vm.Monitor.Advance(elapsed);
        vm.Tick();
    }

    private void OnMonitorWindowRequested(object? sender, EventArgs e)
    {
        if (MonitorWindow is { } open) open.Activate();
        else OpenMonitorWindow(activate: true);
    }

    private void OnMonitorWindowCloseRequested(object? sender, EventArgs e) => MonitorWindow?.Close();

    private void OpenMonitorWindow(bool activate)
    {
        if (MonitorWindow is not null || Vm is not { IsDisposed: false } vm) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var window = PatientMonitorWindow.Show(owner, vm, activate);
        window.Closed += OnMonitorWindowClosed;
        MonitorWindow = window;
        vm.IsMonitorOpen = true;
    }

    private void OnMonitorWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not PatientMonitorWindow window) return;
        window.Closed -= OnMonitorWindowClosed;
        if (ReferenceEquals(MonitorWindow, window)) MonitorWindow = null;
        if (Vm is { IsDisposed: false } vm) vm.IsMonitorOpen = false;
    }
}
