using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The window standard: secondary windows are ShadUI windows with the app icon, drawn at the main window's UI scale;
/// the crash window is built defensively and uses the standard button classes.
/// </summary>
public class WindowStandardTests
{
    private static void AssertScaled(Window window, double scale)
    {
        Assert.IsAssignableFrom<ShadUI.Window>(window);
        Assert.NotNull(window.Icon);
        var host = window.FindControl<LayoutTransformControl>("ScaleHost");
        Assert.NotNull(host);
        var transform = Assert.IsType<ScaleTransform>(host.LayoutTransform);
        Assert.Equal(scale, transform.ScaleX, 6);
        Assert.Equal(scale, transform.ScaleY, 6);
    }

    [AvaloniaFact]
    public void The_viewer_window_follows_the_main_window_scale()
    {
        // The UI scale is shared by every test: whatever happens, it is put back afterwards.
        try
        {
            var scale = UiScaleService.Update(null, new Size(1920, 1080));
            using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: true, SaveAnnotations: false));
            var window = new DicomViewerWindow { DataContext = vm, Width = 1000, Height = 700 };
            window.Show();
            try
            {
                AssertScaled(window, scale);
                Assert.Equal(DicomViewerWindow.MinContentWidth * scale, window.MinWidth, 6);

                var larger = UiScaleService.Update(null, new Size(2560, 1440));   // the main window's scale changes
                AssertScaled(window, larger);
                Assert.Equal(DicomViewerWindow.MinContentHeight * larger, window.MinHeight, 6);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            UiScaleService.Update(null, new Size(2560, 1440));
        }
    }

    [AvaloniaFact]
    public void The_side_panel_window_follows_the_main_window_scale_and_stops_after_closing()
    {
        // The UI scale is shared by every test: whatever happens, it is put back afterwards.
        try
        {
            var scale = UiScaleService.Update(null, new Size(1920, 1080));
            using var vm = new DicomViewerViewModel();
            var window = new ViewerSidePanelWindow { DataContext = vm };
            window.Show();
            try
            {
                AssertScaled(window, scale);
                Assert.Equal(ViewerSidePanelWindow.MinContentWidth * scale, window.MinWidth, 6);
            }
            finally
            {
                window.Close();
            }

            UiScaleService.Update(null, new Size(2560, 1440));
            AssertScaled(window, scale);                                      // closed: no longer follows
        }
        finally
        {
            UiScaleService.Update(null, new Size(2560, 1440));
        }
    }

    [Fact]
    public void The_viewer_window_initial_size_floor_follows_the_UI_scale()
        => Assert.Equal((750d, 525d), DicomViewerWindow.InitialSize(new Size(800, 600), null, 1, 0.75));

    [Fact]
    public void The_minimum_window_sizes_follow_the_UI_scale_but_never_exceed_the_screen()
    {
        // No screen: the scaled size as it is.
        AssertSize(1800, 1200, DicomViewerWindow.MinimumSize(null, 1, 2.5));
        AssertSize(1050, 900, ViewerSidePanelWindow.MinimumSize(null, 1, 2.5));

        // A 1920 × 1080 working area: capped to it, less the room the initial size leaves for the title bar.
        var area = new PixelSize(1920, 1080);
        AssertSize(1800, 1032, DicomViewerWindow.MinimumSize(area, 1, 2.5));      // width fits (cap 1824); height capped
        AssertSize(1824, 1032, DicomViewerWindow.MinimumSize(area, 1, 3));
        AssertSize(1050, 900, ViewerSidePanelWindow.MinimumSize(area, 1, 2.5));
        AssertSize(1920, 1032, ViewerSidePanelWindow.MinimumSize(area, 1, 5));

        // At 150 % OS scaling the same screen is 1280 × 720 DIP.
        AssertSize(1216, 672, DicomViewerWindow.MinimumSize(new PixelSize(1920, 1080), 1.5, 2.5));

        // Small enough to fit: unchanged.
        AssertSize(540, 360, DicomViewerWindow.MinimumSize(area, 1, 0.75));
    }

    /// <summary>Width and height to 6 decimal places (the caps multiply by 0.95).</summary>
    private static void AssertSize(double width, double height, (double Width, double Height) actual)
    {
        Assert.Equal(width, actual.Width, 6);
        Assert.Equal(height, actual.Height, 6);
    }

    [AvaloniaFact]
    public void The_crash_window_builds_without_app_resources_and_uses_the_standard_button_classes()
    {
        foreach (var lookup in new Func<string, object?>[] { _ => null, _ => throw new InvalidOperationException("half loaded") })
        {
            var window = CrashHandler.CreateMessageWindow("Something failed.", owner: null, lookup);
            var buttons = window.GetLogicalDescendants().OfType<Button>().ToList();
            Assert.Equal(2, buttons.Count);
            Assert.Equal("Open Log Folder", buttons[0].Content);
            Assert.Contains("Outline", buttons[0].Classes);
            Assert.Equal("Continue", buttons[1].Content);
            Assert.Contains("Primary", buttons[1].Classes);
            Assert.NotNull(window.Background);
            Assert.NotNull(window.Icon);
            Assert.Equal("Something failed.", window.GetLogicalDescendants().OfType<SelectableTextBlock>().Single().Text);
        }
    }

    [AvaloniaFact]
    public void The_crash_window_uses_the_theme_background_and_foreground()
    {
        var background = CrashHandler.AppResource("WindowBackgroundColor");
        var foreground = CrashHandler.AppResource("ForegroundColor");
        Assert.NotNull(background);
        Assert.NotNull(foreground);
        var window = CrashHandler.CreateMessageWindow("x", owner: null, CrashHandler.AppResource);
        Assert.Same(background, window.Background);
        Assert.Same(foreground, window.GetLogicalDescendants().OfType<SelectableTextBlock>().Single().Foreground);
    }

    [Fact]
    public void The_main_window_mode_uses_native_deferred_full_screen_on_macOS()
    {
        Assert.Equal(
            new MainWindow.WindowModeSpec(WindowDecorations.Full, CanResize: true, CanMinimize: false, WindowState.Normal, DeferFullScreenOnOpen: true),
            MainWindow.ModeFor(fullScreen: true, isMacOs: true, isVisible: false));
        Assert.Equal(
            new MainWindow.WindowModeSpec(WindowDecorations.Full, CanResize: true, CanMinimize: false, WindowState.FullScreen, DeferFullScreenOnOpen: false),
            MainWindow.ModeFor(fullScreen: true, isMacOs: true, isVisible: true));
        Assert.Equal(
            new MainWindow.WindowModeSpec(WindowDecorations.Full, CanResize: true, CanMinimize: true, WindowState.Maximized, DeferFullScreenOnOpen: false),
            MainWindow.ModeFor(fullScreen: false, isMacOs: true, isVisible: false));
        Assert.Equal(
            new MainWindow.WindowModeSpec(WindowDecorations.Full, CanResize: true, CanMinimize: true, WindowState.Maximized, DeferFullScreenOnOpen: false),
            MainWindow.ModeFor(fullScreen: false, isMacOs: true, isVisible: true));
        Assert.Equal(
            new MainWindow.WindowModeSpec(WindowDecorations.None, CanResize: false, CanMinimize: false, WindowState.FullScreen, DeferFullScreenOnOpen: false),
            MainWindow.ModeFor(fullScreen: true, isMacOs: false, isVisible: false));
        Assert.Equal(
            new MainWindow.WindowModeSpec(WindowDecorations.Full, CanResize: true, CanMinimize: true, WindowState.Maximized, DeferFullScreenOnOpen: false),
            MainWindow.ModeFor(fullScreen: false, isMacOs: false, isVisible: false));
    }

    [AvaloniaFact]
    public void The_main_window_enters_full_screen_after_opening_when_enabled()
    {
        var previousFullScreen = UiScaleService.Settings.StartFullScreen;
        MainWindow? window = null;
        try
        {
            UiScaleService.Settings.StartFullScreen = true;
            window = new MainWindow();
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(WindowState.FullScreen, window.WindowState);
        }
        finally
        {
            window?.Close();
            UiScaleService.Settings.StartFullScreen = previousFullScreen;
            UiScaleService.Update(null, new Size(2560, 1440));
        }
    }
}
