using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of the Site Workspace's Floor Maps tab with a synthetic floor drawing and placed units, at the laptop
/// size (2133 × 1200) in both themes. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
/// </summary>
public sealed class FloorMapScreenshotTests
{
    /// <summary>A plain floor drawing: outer walls, a corridor and six rooms with door gaps, black on white.</summary>
    internal static MapBitmap Floor(int width = 1600, int height = 1000)
    {
        var image = MapBitmap.Blank(width, height);
        void Line(int x1, int y1, int x2, int y2)
        {
            for (var x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++)
            for (var y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++)
            for (var t = -3; t <= 3; t++)
            {
                var (px, py) = x1 == x2 ? (x + t, y) : (x, y + t);
                if (px < 0 || py < 0 || px >= width || py >= height) continue;
                var i = (py * width + px) * 4;
                image.Bgra[i] = image.Bgra[i + 1] = image.Bgra[i + 2] = 20;
            }
        }

        Line(60, 60, 1540, 60);
        Line(60, 940, 1540, 940);
        Line(60, 60, 60, 940);
        Line(1540, 60, 1540, 940);
        // The corridor between two rows of rooms, with door gaps.
        foreach (var y in new[] { 440, 560 })
            for (var x = 60; x < 1540; x += 370)
            {
                Line(x, y, x + 140, y);
                Line(x + 220, y, x + 370, y);
            }

        foreach (var x in new[] { 430, 800, 1170 })
        {
            Line(x, 60, x, 440);
            Line(x, 560, x, 940);
        }

        return image;
    }

    private static void Settle()
    {
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    [AvaloniaFact]
    public void Screenshots_of_the_floor_maps_tab()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var siteId = EquipmentManager.GetUnits().Where(u => u.SiteID is not null).GroupBy(u => u.SiteID!.Value).OrderByDescending(g => g.Count()).First().Key;
        var units = EquipmentManager.GetUnits().Where(u => u.SiteID == siteId).ToList();

        var drawing = Path.Combine(Path.GetTempPath(), "olympus-floor-map-shots", Guid.NewGuid().ToString("N"), "Level 1.png");
        Directory.CreateDirectory(Path.GetDirectoryName(drawing)!);
        File.WriteAllBytes(drawing, FloorMapFiles.Png(Floor()));
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        try
        {
            FloorMapManager.Add(new SiteFloorMap { SiteId = siteId, Building = "Main Building", Floor = "Ground floor", PixelWidth = 1600, PixelHeight = 1000 }, drawing);
            var level1 = FloorMapManager.Add(new SiteFloorMap { SiteId = siteId, Building = "Main Building", Floor = "Level 1", SortOrder = 1, PixelWidth = 1600, PixelHeight = 1000 }, drawing);
            var rooms = new[] { (0.16, 0.25), (0.39, 0.25), (0.62, 0.25), (0.85, 0.25), (0.16, 0.75), (0.39, 0.75), (0.62, 0.75) };
            for (var i = 0; i < Math.Min(rooms.Length, units.Count - 1); i++)
                FloorMapManager.PlaceMarker(units[i].id!.Value, level1, new MapPoint(rooms[i].Item1, rooms[i].Item2));

            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                var home = new HomeViewModel(new PageFactory(p => p == ApplicationPageNames.SiteWorkspace ? new SiteWorkspaceViewModel() : new DashboardViewModel()));
                var window = new Window { Width = 2133, Height = 1200, Content = new HomeView { DataContext = home } };
                window.Show();
                Settle();
                home.OpenSiteWorkspace(siteId, null);
                Settle();
                var workspace = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
                workspace.SelectedTab = workspace.Tabs.Single(t => t.Kind == WorkspaceTabKind.FloorMaps);
                Settle();
                workspace.FloorMapsHost!.SelectFloorCommand.Execute(level1);
                workspace.FloorMapsHost.MarkerClicked(units[0].id!.Value);
                Settle();
                using (var frame = window.CaptureRenderedFrame())
                    frame!.Save(Path.Combine(folder, $"FloorMaps-{theme.ToLowerInvariant()}-laptop.png"), new PngBitmapEncoderOptions());
                window.Close();
                (home.CurrentView as IDisposable)?.Dispose();
            }
        }
        finally
        {
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
            Directory.Delete(Path.GetDirectoryName(drawing)!, recursive: true);
        }
    }
}
