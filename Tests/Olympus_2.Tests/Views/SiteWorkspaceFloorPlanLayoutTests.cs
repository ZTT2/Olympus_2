using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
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
///     The Site Workspace Units tab's Floor Plan view laid out at a laptop size: the shared RoomFloorPlan shows a tile per
///     unit with as many per row as fit, long models wrap instead of being cut off, and a tile opens the details pane.
/// </summary>
public class SiteWorkspaceFloorPlanLayoutTests
{
    private const string LongModel = "Somatom Definition Edge Plus Dual Source Spectral";

    [AvaloniaFact]
    public void The_units_floor_plan_fits_the_list_wraps_long_models_and_a_tile_opens_the_details_pane()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, _) = db.AddSiteAndUnit();
        for (var i = 2; i <= 4; i++)
            EquipmentManager.AddUnit(new Units
            {
                SiteID = site.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = LongModel, SerialNumber = $"SN-{i}", Room = $"CT {i}",
                Department = "Radiology"
            });
        GlobalConfig.currentUser = new User { UserId = 98, Username = "phys.units", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value);
            page.GoTo(WorkspaceTabKind.Units);
            page.IsUnitsFloorPlan = true;
            var view = new SiteWorkspaceView { DataContext = page };
            var window = new Window { Width = 1366, Height = 768, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var plan = view.GetVisualDescendants().OfType<RoomFloorPlan>().Single(p => p.Name == "UnitFloorPlan");
                Assert.True(plan.IsEffectivelyVisible);
                Assert.False(view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "RowList").IsVisible);
                Assert.True(page.UnitTileColumns >= 2, $"{page.UnitTileColumns} tiles per row");
                Assert.Equal(page.UnitTileColumns, plan.Columns);
                var tiles = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("RoomTile")).ToList();
                Assert.Equal(4, tiles.Count);
                Assert.All(tiles, t => Assert.True(t.Bounds.Width <= plan.Bounds.Width + 0.5, "a tile fits the plan"));
                // Each face fills its tile, so the tiles of a row are the same width whatever their text.
                Assert.All(tiles, t =>
                {
                    var face = t.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("RoomTileFace"));
                    Assert.True(face.Bounds.Width >= t.Bounds.Width - 1, $"face {face.Bounds.Width} in a tile of {t.Bounds.Width}: " + string.Join(" < ", face.GetVisualAncestors().TakeWhile(a => a != t).Select(a => $"{a.GetType().Name}({(a as Control)?.Name}) {a.Bounds.Width} {(a as Layoutable)?.HorizontalAlignment}")));
                });

                // The model is read whole: it wraps, never ends in an ellipsis.
                var models = plan.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == $"Siemens {LongModel}").ToList();
                Assert.Equal(3, models.Count);
                Assert.All(models, t =>
                {
                    Assert.Equal(TextWrapping.Wrap, t.TextWrapping);
                    Assert.Equal(TextTrimming.None, t.TextTrimming);
                });

                // A tile opens the details pane; the plan narrows and keeps whole tiles.
                tiles[0].Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(page.HasDetail);
                Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("DetailPane")).IsVisible);
                Assert.Equal(page.UnitTileColumns, plan.Columns);
                Assert.Contains(page.UnitFloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles), t => t.IsSelected);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Theory]
    [InlineData(880, 280, 12, 3)]
    [InlineData(100, 280, 12, 1)]
    [InlineData(1200, 280, 12, 4)]
    public void The_tiles_per_row_are_as_many_as_fit(double width, double min, double gap, int expected) =>
        Assert.Equal(expected, RoomFloorPlan.FitCount(width, min, gap));
}
