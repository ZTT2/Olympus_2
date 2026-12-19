using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class MainWindow : ShadUI.Window
{
    private Screen? _screen;
    private double _appliedScale = -1;
    private bool _deferFullScreenOnOpen;

    public MainWindow()
    {
        InitializeComponent();

        PlaceOnPrimaryScreen();
        ApplyWindowMode();
        ApplyScale(useClientArea: false); // correct scale before the first frame is drawn

        Opened += (_, _) =>
        {
            RefreshScreenAndScale();
            if (_deferFullScreenOnOpen)
            {
                _deferFullScreenOnOpen = false;
                Dispatcher.UIThread.Post(() =>
                {
                    if (UiScaleService.Settings.StartFullScreen && WindowState != WindowState.FullScreen)
                        WindowState = WindowState.FullScreen;
                }, DispatcherPriority.Loaded);
            }
        };
        ScalingChanged += (_, _) => RefreshScreenAndScale();   // OS scaling changed / moved to a different-DPI monitor
        PositionChanged += (_, _) => RefreshScreenAndScale();  // dragged to another monitor (windowed mode)
        Screens.Changed += (_, _) => RefreshScreenAndScale();  // monitor plugged in / unplugged / resolution changed

        // Settings page changes (UI scale, full screen) apply straight away.
        UiScaleService.SettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) => UiScaleService.SettingsChanged -= OnDisplaySettingsChanged;

        // The idle lock (D227): input in any Olympus window counts; a timer checks the idle time and watches a sign-out question.
        IdleLockInput.Install();
        _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _idleTimer.Tick += (_, _) => OnIdleTick();
        Opened += (_, _) => _idleTimer.Start();
        Closed += (_, _) => _idleTimer.Stop();
    }

    private readonly DispatcherTimer _idleTimer;
    private IdleLockViewModel? _idleLock;
    private int _quietTicks;
    private int _dialogsBeforeSignOut;

    /// <summary>The windows the lock hid, shown again when it lifts.</summary>
    private readonly List<Window> _coveredWindows = new();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_idleLock is not null)
        {
            _idleLock.Lock.LockChanged -= OnLockChanged;
            _idleLock.PropertyChanged -= OnIdleLockPropertyChanged;
        }

        _idleLock = (DataContext as MainViewModel)?.IdleLock;
        IdleLockInput.Target = _idleLock?.Lock;
        if (DataContext is MainViewModel main) main.CloseOpenDialogs = () => CloseDialogs(this);
        if (_idleLock is not null)
        {
            _idleLock.Lock.LockChanged += OnLockChanged;
            _idleLock.PropertyChanged += OnIdleLockPropertyChanged;
        }
    }

    // Sign out instead pressed: the dialogs already open (an editor left open) are not the sign-out question.
    private void OnIdleLockPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IdleLockViewModel.IsSigningOut) && _idleLock?.IsSigningOut == true)
        {
            _quietTicks = 0;
            _dialogsBeforeSignOut = OpenDialogs(this);
        }
    }

    private void OnIdleTick()
    {
        if (_idleLock is null) return;
        _idleLock.Check();
        if (!_idleLock.IsSigningOut)
        {
            _quietTicks = 0;
            return;
        }

        // Sign out instead is waiting on a question (unsaved changes, a running simulation). Once no new dialog is open in
        // this window for two ticks and no simulation is being stopped, the question was answered: still signed in, the
        // lock screen comes back.
        var busy = DataContext is MainViewModel { IsStoppingSimulation: true } || OpenDialogs(this) > _dialogsBeforeSignOut;
        _quietTicks = busy ? 0 : _quietTicks + 1;
        if (_quietTicks >= 2)
        {
            _quietTicks = 0;
            _idleLock.SignOutQuestionClosed();
        }
    }

    /// <summary>Closes the dialogs of every dialog host under <paramref name="root"/>, without an answer.</summary>
    internal static void CloseDialogs(Control root)
    {
        foreach (var host in root.GetVisualDescendants().OfType<ShadUI.DialogHost>().ToList()) host.Manager?.Dispose();
    }

    private static int OpenDialogs(Control root) =>
        root.GetVisualDescendants().OfType<ShadUI.DialogHost>().Count(HasOpenDialog);

    // ShadUI keeps its open-dialog flag internal; it is read through the property registry by its registered name.
    internal static bool HasOpenDialog(ShadUI.DialogHost host) =>
        (AvaloniaPropertyRegistry.Instance.FindRegistered(host, "HasOpenDialog") ?? AvaloniaPropertyRegistry.Instance.FindRegistered(host, "IsDialogOpen"))
        is { } property && host.GetValue(property) is true;

    /// <summary>Locked: the other windows that may show PHI are hidden; unlocked: they come back where they were.</summary>
    private void OnLockChanged(object? sender, EventArgs e)
    {
        if (_idleLock?.IsLocked == true)
        {
            var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            foreach (var window in IdleLockInput.WindowsToCover(desktop?.Windows ?? [], this))
            {
                _coveredWindows.Add(window);
                window.Closed += ForgetCovered;
                window.Hide();
            }

            return;
        }

        var covered = _coveredWindows.ToList();
        _coveredWindows.Clear();
        foreach (var window in covered)
        {
            window.Closed -= ForgetCovered;
            window.Show();
        }
    }

    private void ForgetCovered(object? sender, EventArgs e)
    {
        if (sender is Window window) _coveredWindows.Remove(window);
    }

    /// <summary>
    ///     Closing the window by its X button or Alt+F4 asks the same "Exit Olympus?" question as Exit Olympus… in
    ///     the account menu: the window stays open and the exit command runs, which closes the app only when the
    ///     user confirms. A close the app itself asked for (the confirmed exit, the operating system shutting down)
    ///     goes through.
    /// </summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing && DataContext is MainViewModel main)
        {
            e.Cancel = true;
            main.ExitCommand.Execute(null);
        }

        base.OnClosing(e);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        var fullScreen = UiScaleService.Settings.StartFullScreen;
        if (fullScreen != (WindowState == WindowState.FullScreen))
            ApplyWindowMode();
        _appliedScale = -1; // force the new scale through even if detection returns the same screen
        ApplyScale(useClientArea: IsVisible);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // Full-screen transitions (macOS animates them) and manual resizing change the client area.
        if (change.Property == ClientSizeProperty && IsVisible)
            ApplyScale(useClientArea: true);
    }

    /// <summary>Starts the window on the primary monitor, sized to its working area.</summary>
    private void PlaceOnPrimaryScreen()
    {
        try
        {
            var screens = Screens;
            _screen = screens.Primary ?? (screens.ScreenCount > 0 ? screens.All[0] : null);
            if (_screen is null)
                return;

            var area = _screen.WorkingArea;
            var scaling = _screen.Scaling > 0 ? _screen.Scaling : 1.0;
            Position = area.Position;
            Width = area.Width / scaling;
            Height = area.Height / scaling;
        }
        catch (Exception e)
        {
            Services.LogService.Error("Could not query screens", e);
        }
    }

    internal readonly record struct WindowModeSpec(
        WindowDecorations Decorations,
        bool CanResize,
        bool CanMinimize,
        WindowState State,
        bool DeferFullScreenOnOpen);

    // On macOS, native full screen needs Full decorations + CanResize, and Avalonia.Native.WindowImpl::Show
    // overwrites a pre-show FullScreen state with Maximized when the window starts sized to WorkingArea.
    internal static WindowModeSpec ModeFor(bool fullScreen, bool isMacOs, bool isVisible)
    {
        if (!fullScreen)
            return new(WindowDecorations.Full, CanResize: true, CanMinimize: true, WindowState.Maximized, DeferFullScreenOnOpen: false);

        if (isMacOs)
            return new(WindowDecorations.Full, CanResize: true, CanMinimize: false, isVisible ? WindowState.FullScreen : WindowState.Normal, DeferFullScreenOnOpen: !isVisible);

        return new(WindowDecorations.None, CanResize: false, CanMinimize: false, WindowState.FullScreen, DeferFullScreenOnOpen: false);
    }

    private void ApplyWindowMode()
    {
        var mode = ModeFor(UiScaleService.Settings.StartFullScreen, OperatingSystem.IsMacOS(), IsVisible);
        _deferFullScreenOnOpen = mode.DeferFullScreenOnOpen;
        WindowDecorations = mode.Decorations;
        CanResize = mode.CanResize;
        CanMinimize = mode.CanMinimize;
        WindowState = mode.State;
    }

    private void RefreshScreenAndScale()
    {
        try
        {
            _screen = Screens.ScreenFromWindow(this) ?? Screens.Primary ?? _screen;
        }
        catch (Exception e)
        {
            Services.LogService.Error("Could not determine current screen", e);
        }

        ApplyScale(useClientArea: IsVisible);
    }

    private void ApplyScale(bool useClientArea)
    {
        var scale = UiScaleService.Update(_screen, useClientArea ? ClientSize : null);
        if (Math.Abs(scale - _appliedScale) < 0.001)
            return;

        _appliedScale = scale;
        UiScaleService.ApplyScale(ScaleHost, scale);
        Services.LogService.Info($"{UiScaleService.LastDetection}");
    }
}
