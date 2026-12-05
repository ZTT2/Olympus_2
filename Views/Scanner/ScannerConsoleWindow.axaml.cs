using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.Services;

namespace Olympus_2.Views.Scanner;

/// <summary>
/// The scanner console window (D258): one exam's room and gantry panel. The Scanner page opens and closes it (D37); it never disposes
/// its view model. F11 fills the screen without a frame (scanner mode), Esc goes back.
/// </summary>
public partial class ScannerConsoleWindow : ShadUI.Window
{
    public ScannerConsoleWindow()
    {
        InitializeComponent();
        UiScaleService.FollowScale(this, ScaleHost);
        Width = 1500;
        Height = 900;
        KeyDown += OnKeyDown;
    }

    /// <summary>True while the window fills its screen without a frame.</summary>
    public bool IsFullScreen => WindowState == WindowState.FullScreen;

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11) { SetFullScreen(!IsFullScreen); e.Handled = true; }
        else if (e.Key == Key.Escape && IsFullScreen) { SetFullScreen(false); e.Handled = true; }
    }

    /// <summary>Fills the screen without a frame, or goes back to a normal window.</summary>
    public void SetFullScreen(bool fullScreen)
    {
        WindowDecorations = fullScreen ? WindowDecorations.None : WindowDecorations.Full;
        CanResize = !fullScreen;
        WindowState = fullScreen ? WindowState.FullScreen : WindowState.Normal;
    }
}
