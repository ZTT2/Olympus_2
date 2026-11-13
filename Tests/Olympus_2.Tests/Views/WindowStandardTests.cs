using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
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
            UiScaleService.Update(null, new Size(2560, 1440));
        }
    }

    [AvaloniaFact]
    public void The_side_panel_window_follows_the_main_window_scale_and_stops_after_closing()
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
        AssertScaled(window, scale);                                          // closed: no longer follows
    }

    [Fact]
    public void The_viewer_window_initial_size_floor_follows_the_UI_scale()
        => Assert.Equal((750d, 525d), DicomViewerWindow.InitialSize(new Size(800, 600), null, 1, 0.75));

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
}
