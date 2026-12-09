using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// A page window: a page popped out of the main window (Pop out, Ctrl+Shift+O) for a second monitor, as the DICOM Viewer opens
/// saved series in <see cref="DicomViewerWindow"/>. Closing it disposes the page (<see cref="PageWindowViewModel.Close"/>);
/// sign-out closes every one (<see cref="CloseAll"/>). The idle lock covers it like every other window.
/// </summary>
public partial class PageWindow : ShadUI.Window
{
    public PageWindow()
    {
        InitializeComponent();
        UiScaleService.FollowScale(this, ScaleHost, ApplyMinimumSize);
        Opened += (_, _) => ApplyMinimumSize(UiScaleService.CurrentScale);
        // Ctrl+F and the page's other list shortcuts work as in the main window; Esc is left to the page and its dialogs.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private void ApplyMinimumSize(double scale)
    {
        var screen = (IsVisible ? Screens.ScreenFromWindow(this) : null)
                     ?? (Owner is Window owner ? owner.Screens.ScreenFromWindow(owner) : null);
        var (width, height) = DicomViewerWindow.MinimumSize(screen?.WorkingArea.Size, screen?.Scaling ?? 1, scale);
        MinWidth = width;
        MinHeight = height;
    }

    /// <summary>Ctrl+W (Cmd+W) closes the window.</summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.W || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) return;
        Close();
        e.Handled = true;
    }

    /// <summary>The page windows open now.</summary>
    private static readonly List<PageWindow> OpenWindows = new();

    public static int OpenCount => OpenWindows.Count;

    /// <summary>The page windows open now, oldest first (tests).</summary>
    internal static IReadOnlyList<PageWindow> OpenNow => OpenWindows.ToList();

    /// <summary>
    /// Shows <paramref name="vm"/> in a new page window, over the main window when there is one (the size the DICOM Viewer's
    /// windows take); closing the window closes the view model.
    /// </summary>
    public static PageWindow Show(PageWindowViewModel vm)
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        var window = new PageWindow { DataContext = vm };
        if (owner is not null)
        {
            var screen = owner.Screens.ScreenFromWindow(owner);
            (window.Width, window.Height) = DicomViewerWindow.InitialSize(owner.Bounds.Size, screen?.WorkingArea.Size, screen?.Scaling ?? 1, UiScaleService.CurrentScale);
        }
        window.Closed += (_, _) =>
        {
            OpenWindows.Remove(window);
            vm.Close();
        };
        OpenWindows.Add(window);
        // Unowned, so it can sit on another monitor and stay up when the main window is minimised.
        window.Show();
        return window;
    }

    /// <summary>Closes every page window (on sign-out, while the account that opened them is still signed in).</summary>
    public static void CloseAll()
    {
        foreach (var window in OpenWindows.ToList()) window.Close();
    }
}
