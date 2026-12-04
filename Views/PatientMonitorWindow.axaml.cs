using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The patient monitor window: the Sim Med patient monitor for the students' screen. It shares the Sim Med page's view
/// model and never disposes it; the page's view opens and closes it (D37). It runs the simulated patient on once per
/// frame (<see cref="TopLevel.RequestAnimationFrame"/>) while it is open. It has no owner, so minimising the main window
/// (the instructor console) leaves it on screen; it closes with the main window instead.
/// </summary>
public partial class PatientMonitorWindow : ShadUI.Window, Services.IIdleLockExempt
{
    /// <summary>Content size at the 2560 × 1440 reference canvas when it opens as a window (one screen only).</summary>
    public const double InitialWidth = 1600;
    public const double InitialHeight = 1000;

    private WaveformTrace[] _traces = [];
    private TimeSpan? _lastFrame;
    private bool _running;
    private bool _fullScreenOnOpen;

    public PatientMonitorWindow()
    {
        InitializeComponent();
        UiScaleService.FollowScale(this, ScaleHost);
        Opened += OnOpened;
        Closed += (_, _) => _running = false;
        KeyDown += OnKeyDown;
    }

    /// <summary>True while the window fills its screen without a frame.</summary>
    public bool IsFullScreen => WindowState == WindowState.FullScreen;

    private void OnOpened(object? sender, EventArgs e)
    {
        if (_fullScreenOnOpen) SetFullScreen(true);
        _traces = this.GetVisualDescendants().OfType<WaveformTrace>().ToArray();
        _running = true;
        RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan time)
    {
        if (!_running) return;
        if (_lastFrame is { } last && DataContext is SimMedViewModel { IsDisposed: false } vm)
            vm.Monitor.Advance((time - last).TotalSeconds);
        _lastFrame = time;
        foreach (var trace in _traces) trace.InvalidateVisual();
        RequestAnimationFrame(OnFrame);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            SetFullScreen(!IsFullScreen);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && IsFullScreen)
        {
            SetFullScreen(false);
            e.Handled = true;
        }
    }

    /// <summary>Fills the screen without a frame, or goes back to a normal window.</summary>
    public void SetFullScreen(bool fullScreen)
    {
        WindowDecorations = fullScreen ? WindowDecorations.None : WindowDecorations.Full;
        CanResize = !fullScreen;
        WindowState = fullScreen ? WindowState.FullScreen : WindowState.Normal;
    }

    /// <summary>
    /// The screen the patient monitor goes to: the first screen that is not <paramref name="ownerScreen"/> (the one the
    /// main window is on). Null when there is only one screen, or the main window's screen is unknown.
    /// </summary>
    internal static PixelRect? ChooseScreen(IReadOnlyList<PixelRect> screens, PixelRect? ownerScreen)
    {
        if (ownerScreen is not { } own) return null;
        foreach (var screen in screens)
            if (screen != own) return screen;
        return null;
    }

    /// <summary>
    /// Where the window opens on the screen it will fill (<paramref name="bounds"/> in pixels, <paramref name="scaling"/>
    /// its DPI scale): half the screen, centred, so it lies wholly on that screen and full screen picks that one, however
    /// small the screen is next to the main one.
    /// </summary>
    internal static (PixelPoint Position, double Width, double Height) InsideScreen(PixelRect bounds, double scaling)
    {
        var s = scaling > 0 ? scaling : 1;
        return (new PixelPoint(bounds.X + bounds.Width / 4, bounds.Y + bounds.Height / 4), bounds.Width / 2.0 / s, bounds.Height / 2.0 / s);
    }

    /// <summary>
    /// Opens the patient monitor for <paramref name="vm"/>: full screen on another screen when there is one, otherwise a
    /// window of 1600 × 1000 content times the UI scale (capped to the working area) beside <paramref name="owner"/>.
    /// Closes when <paramref name="owner"/> closes. Unless <paramref name="activate"/>, the keyboard stays with the
    /// instructor console.
    /// </summary>
    public static PatientMonitorWindow Show(Window owner, SimMedViewModel vm, bool activate = false)
    {
        var window = new PatientMonitorWindow { DataContext = vm, ShowActivated = activate };
        var ownerScreen = owner.Screens.ScreenFromWindow(owner);
        var other = ChooseScreen(owner.Screens.All.Select(s => s.Bounds).ToList(), ownerScreen?.Bounds);

        if (other is { } bounds)
        {
            // Open wholly inside the other screen, then go full screen there (going full screen first would use the main screen).
            var scaling = owner.Screens.All.FirstOrDefault(s => s.Bounds == bounds)?.Scaling ?? 1;
            var (position, width, height) = InsideScreen(bounds, scaling);
            window.Position = position;
            window.Width = width;
            window.Height = height;
            window._fullScreenOnOpen = true;
        }
        else
        {
            var scaling = ownerScreen?.Scaling ?? 1;
            var width = InitialWidth * UiScaleService.CurrentScale;
            var height = InitialHeight * UiScaleService.CurrentScale;
            if (ownerScreen is not null && scaling > 0)
            {
                width = Math.Min(width, ownerScreen.WorkingArea.Width / scaling * 0.9);
                height = Math.Min(height, ownerScreen.WorkingArea.Height / scaling * 0.9);
            }
            window.Width = width;
            window.Height = height;
            var size = new PixelSize((int)(width * scaling), (int)(height * scaling));
            var wanted = new PixelPoint(owner.Position.X + 48, owner.Position.Y + 48);
            window.Position = ownerScreen is null
                ? wanted
                : ViewerSidePanelWindow.ClampToWorkingArea(wanted, size, ownerScreen.WorkingArea);
        }

        void CloseWithOwner(object? sender, EventArgs e) => window.Close();
        owner.Closed += CloseWithOwner;
        window.Closed += (_, _) => owner.Closed -= CloseWithOwner;

        window.Show();
        return window;
    }
}
