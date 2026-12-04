using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views.SimMed;

/// <summary>
/// One Sim Med panel in its own window (D153), so a station's touchscreen shows only its part of the console. The page's
/// view (<see cref="SimMedView"/>) opens it with <see cref="Show"/>, remembers where it was, and closes it with the page.
/// </summary>
public partial class SimMedPanelWindow : ShadUI.Window, Services.IIdleLockExempt
{
    /// <summary>Initial content size, at the 2560 × 1440 reference canvas, when there is no free screen to fill.</summary>
    public const double InitialWidth = 1280;
    public const double InitialHeight = 900;

    public SimMedPanelWindow()
    {
        InitializeComponent();
        UiScaleService.FollowScale(this, ScaleHost);
        KeyDown += OnKeyDown;
        Opened += (_, _) =>
        {
            if (_fullScreenOnOpen) SetFullScreen(true);
        };
    }

    private bool _fullScreenOnOpen;

    public SimMedPanel Panel { get; private set; }

    public bool IsFullScreen => WindowState == WindowState.FullScreen;

    /// <summary>The control a panel shows: the same views as the console, on the page's view model.</summary>
    internal static Control ContentFor(SimMedPanel panel) => panel switch
    {
        SimMedPanel.Run => new SimMedRunView(),
        SimMedPanel.Treat => new SimMedTreatView(),
        SimMedPanel.Imaging => new SimMedImagingView(),
        SimMedPanel.Assess => new SimMedAssessView(),
        SimMedPanel.Plan => new SimMedPlanView(),
        SimMedPanel.Rail => new SimMedRail(),
        SimMedPanel.Bay => new SimMedBaySheet(),
        _ => new SimMedScoreStrip(),
    };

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

    public void SetFullScreen(bool fullScreen)
    {
        WindowDecorations = fullScreen ? WindowDecorations.None : WindowDecorations.Full;
        CanResize = !fullScreen;
        WindowState = fullScreen ? WindowState.FullScreen : WindowState.Normal;
    }

    /// <summary>
    /// The screen a panel goes to: the one it was on last time when that screen is still there; else the first screen
    /// nothing else is on (not the console's, the monitor's or another panel's); null when every screen is taken.
    /// </summary>
    internal static PixelRect? ChooseScreen(IReadOnlyList<PixelRect> screens, IReadOnlyCollection<PixelRect> taken, PixelPoint? remembered)
    {
        if (remembered is { } at && screens.FirstOrDefault(s => s.Position == at) is { Width: > 0 } same) return same;
        foreach (var screen in screens)
            if (!taken.Contains(screen)) return screen;
        return null;
    }

    /// <summary>
    /// Opens <paramref name="panel"/> for <paramref name="vm"/>: full screen on <paramref name="screen"/> when given
    /// (a free screen, or the one it was on), otherwise a window beside <paramref name="owner"/>, offset by
    /// <paramref name="cascade"/> so several don't stack exactly. Closes when <paramref name="owner"/> closes.
    /// </summary>
    public static SimMedPanelWindow Show(Window owner, SimMedViewModel vm, SimMedPanel panel, PixelRect? screen, bool fullScreen, int cascade)
    {
        var window = new SimMedPanelWindow { DataContext = vm, Panel = panel, Title = $"Sim Med · {SimMedPanels.Name(panel)}" };
        window.PanelHost.Content = ContentFor(panel);
        if (screen is { } bounds)
        {
            var scaling = owner.Screens.All.FirstOrDefault(s => s.Bounds == bounds)?.Scaling ?? 1;
            var (position, width, height) = PatientMonitorWindow.InsideScreen(bounds, scaling);
            window.Position = position;
            window.Width = width;
            window.Height = height;
            window._fullScreenOnOpen = fullScreen;
        }
        else
        {
            var ownerScreen = owner.Screens.ScreenFromWindow(owner);
            var scaling = ownerScreen?.Scaling ?? 1;
            var width = InitialWidth * UiScaleService.CurrentScale;
            var height = InitialHeight * UiScaleService.CurrentScale;
            if (ownerScreen is not null && scaling > 0)
            {
                width = Math.Min(width, ownerScreen.WorkingArea.Width / scaling * 0.8);
                height = Math.Min(height, ownerScreen.WorkingArea.Height / scaling * 0.8);
            }

            window.Width = width;
            window.Height = height;
            var size = new PixelSize((int)(width * scaling), (int)(height * scaling));
            var wanted = new PixelPoint(owner.Position.X + 64 + 40 * cascade, owner.Position.Y + 64 + 40 * cascade);
            window.Position = ownerScreen is null ? wanted : ViewerSidePanelWindow.ClampToWorkingArea(wanted, size, ownerScreen.WorkingArea);
        }

        void CloseWithOwner(object? sender, EventArgs e) => window.Close();
        owner.Closed += CloseWithOwner;
        window.Closed += (_, _) => owner.Closed -= CloseWithOwner;
        window.Show();
        return window;
    }
}
