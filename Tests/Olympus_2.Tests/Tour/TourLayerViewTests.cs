using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Tour;

/// <summary>The tour's layer over the shell: the callout sits beside the step's control, or in the middle when the control is not on screen.</summary>
public class TourLayerViewTests
{
    [AvaloniaFact]
    public void The_callout_points_at_the_sidebar_item_and_falls_back_to_the_middle_for_a_hidden_control()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        Window? window = null;
        try
        {
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            var view = new HomeView { DataContext = home };
            window = TestWindows.Show(view, 1600, 1000);
            var layer = view.GetVisualDescendants().OfType<TourLayerView>().Single();
            var highlight = layer.FindControl<Border>("Highlight")!;
            var callout = layer.FindControl<Border>("Callout")!;
            var sidebarItem = view.FindControl<Control>("SidebarDashboard")!;

            home.StartTour();
            Dispatcher.UIThread.RunJobs();
            layer.Place();

            Assert.True(callout.IsVisible);
            Assert.True(highlight.IsVisible);
            var item = sidebarItem.TranslatePoint(default, layer)!.Value;
            Assert.True(Canvas.GetLeft(highlight) < item.X && Canvas.GetTop(highlight) < item.Y);
            Assert.True(Canvas.GetLeft(callout) >= item.X + sidebarItem.Bounds.Width);   // at its right

            // Step 2 points at My open drafts, which a page with no drafts does not show: the callout goes in the middle.
            home.Tour.NextCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            layer.Place();
            Assert.True(callout.IsVisible);
            Assert.False(highlight.IsVisible);
            Assert.Equal((layer.Bounds.Width - callout.DesiredSize.Width) / 2, Canvas.GetLeft(callout), 1);

            home.Tour.SkipCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(callout.IsVisible);
            Assert.False(highlight.IsVisible);
        }
        finally
        {
            window?.Close();
            GlobalConfig.currentUser = null;
        }
    }
}
