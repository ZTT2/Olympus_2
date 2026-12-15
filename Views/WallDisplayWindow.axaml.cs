using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The wall display window (Q84): full screen, no frame. Exempt from the idle lock like the Sim Med panel windows (it must stay up with
/// nobody at the keyboard and shows no patient data); the main window is locked while it is open (<see cref="WallDisplayController"/>).
/// It reads again every minute. Every key is swallowed except Esc, which leaves; the content takes no pointer input.
/// </summary>
public partial class WallDisplayWindow : ShadUI.Window, IIdleLockExempt
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(WallDisplayViewModel.RefreshSeconds) };

    public WallDisplayWindow()
    {
        InitializeComponent();
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        WindowState = WindowState.FullScreen;
        Topmost = true;
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => e.Handled = true, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _timer.Tick += (_, _) => (DataContext as WallDisplayViewModel)?.Refresh();
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Raised when the user presses Esc: the host closes the window and the main window stays locked.</summary>
    public event EventHandler? LeaveRequested;

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape) LeaveRequested?.Invoke(this, EventArgs.Empty);
    }
}
