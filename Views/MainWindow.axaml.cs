using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class MainWindow : ShadUI.Window
{
    private Screen? _screen;
    private double _appliedScale = -1;

    public MainWindow()
    {
        InitializeComponent();

        PlaceOnPrimaryScreen();
        ApplyWindowMode();
        ApplyScale(useClientArea: false); // correct scale before the first frame is drawn

        Opened += (_, _) => RefreshScreenAndScale();
        ScalingChanged += (_, _) => RefreshScreenAndScale();   // OS scaling changed / moved to a different-DPI monitor
        PositionChanged += (_, _) => RefreshScreenAndScale();  // dragged to another monitor (windowed mode)
        Screens.Changed += (_, _) => RefreshScreenAndScale();  // monitor plugged in / unplugged / resolution changed

        // Settings page changes (UI scale, full screen) apply straight away.
        UiScaleService.SettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) => UiScaleService.SettingsChanged -= OnDisplaySettingsChanged;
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

    private void ApplyWindowMode()
    {
        if (UiScaleService.Settings.StartFullScreen)
        {
            WindowDecorations = WindowDecorations.None;
            CanResize = false;
            WindowState = WindowState.FullScreen;
        }
        else
        {
            WindowDecorations = WindowDecorations.Full;
            CanResize = true;
            CanMinimize = true;
            WindowState = WindowState.Maximized;
        }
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
