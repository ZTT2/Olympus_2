using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Shell;

/// <summary>
/// 31 corrections, item 2: the sign-in screen's text boxes drew their edges faint and partly missing, because the whole UI is laid
/// out on the 2560 × 1440 canvas and scaled down (0.83 on a 1920 × 1080 laptop at 150 %, 0.6 at the least), which made a 1 px edge
/// less than a pixel of the screen. Their edge is now one screen pixel at any scale.
/// </summary>
public class InputEdgeScaleTests
{
    [Fact]
    public void An_input_s_edge_is_one_screen_pixel_at_every_UI_scale_and_never_thinner_than_1()
    {
        Assert.Equal(1, UiScaleService.InputEdgeWidth(1));
        Assert.Equal(1, UiScaleService.InputEdgeWidth(1.6));             // scaled up: the plain 1 px edge is already wider
        Assert.Equal(1 / 0.83, UiScaleService.InputEdgeWidth(0.83), 6);
        Assert.Equal(1 / 0.6, UiScaleService.InputEdgeWidth(0.6), 6);
        Assert.Equal(2, UiScaleService.InputEdgeWidth(0.25));            // never thicker than 2
        Assert.Equal(1, UiScaleService.InputEdgeWidth(0));
    }

    [AvaloniaFact]
    public void The_sign_in_text_boxes_keep_a_whole_edge_when_the_UI_is_scaled_down()
    {
        using var db = TestDatabase.Create();
        var view = new LoginView { DataContext = new LoginViewModel() };
        var host = new LayoutTransformControl { Child = view };
        var window = new Window { Width = 1700, Height = 1060, Content = host };
        window.Show();
        try
        {
            foreach (var scale in new[] { 0.664, 2133.0 / 2560, 1.0 })
            {
                UiScaleService.ApplyScale(host, scale);
                Dispatcher.UIThread.RunJobs();
                foreach (var name in new[] { "UsernameBox", "PasswordBox" })
                {
                    var box = view.FindControl<TextBox>(name)!;
                    var edge = box.BorderThickness;
                    Assert.True(edge.Left * scale >= 0.999 && edge.Right * scale >= 0.999 && edge.Top * scale >= 0.999 && edge.Bottom * scale >= 0.999,
                        $"{name} at {scale:0.00}: edge {edge} draws thinner than a screen pixel");
                }
            }
        }
        finally
        {
            UiScaleService.ApplyScale(host, 1);
            window.Close();
        }
    }
}
