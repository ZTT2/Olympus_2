using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// QC-09: a large site builds only the floor plan rows in view (the QC page's RoomFloorPlan virtualises; the shared control
/// does not by default), the open site shows skeleton rows only while it is read, and the overview builds only its open tab.
/// </summary>
public class QcVirtualisationTests
{
    private static (TestDatabase Db, QualityControlViewModel Page) LargeSite(int units)
    {
        var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        for (var i = 2; i <= units; i++)
            EquipmentManager.AddUnit(new Units
            {
                SiteID = site.SiteID, Modality = i % 2 == 0 ? Modalities.CT : Modalities.MRI, Make = "GE", Model = $"Model {i}",
                SerialNumber = $"SN-V-{i}", Room = $"{i}", Department = "Radiology"
            });
        GlobalConfig.currentUser = new User { UserId = 99, Username = "phys.virtual", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        var page = new QualityControlViewModel();
        page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
        return (db, page);
    }

    [AvaloniaFact]
    public void A_large_site_builds_only_the_rooms_in_view()
    {
        var (db, page) = LargeSite(160);
        using (db)
        {
            var view = new QualityControlView { DataContext = page };
            var window = new Window { Width = 1366, Height = 768, Content = view };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                var plan = view.GetVisualDescendants().OfType<RoomFloorPlan>().Single(p => p.Name == "FloorPlan");
                Assert.True(plan.IsVirtualizing);
                Assert.False(page.IsReadingSite);
                var built = plan.GetVisualDescendants().OfType<Button>().Count(b => b.DataContext is QcRoomTile);
                Assert.InRange(built, 1, page.Units.Count - 1);

                // Only the open overview tab is built: the Week calendar's day cells come with the tab.
                Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.Name == "WeekArea");
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_shared_floor_plan_builds_every_tile_unless_asked()
    {
        Assert.False(new RoomFloorPlan().IsVirtualizing);
    }
}
