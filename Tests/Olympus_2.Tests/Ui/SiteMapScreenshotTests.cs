using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Maps;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Maps;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>Pictures of the Site Map for the visual review: OLYMPUS_UI_SHOTS is the output folder. The tiles are drawn here.</summary>
public sealed class SiteMapScreenshotTests
{
    private static async Task Settle()
    {
        for (var i = 0; i < 12; i++)
        {
            await Task.Delay(40);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static async Task Save(Window window, string folder, string name, string theme)
    {
        await Settle();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"SiteMap-{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
    }

    private static void AddSites()
    {
        (string City, string State, double Latitude, double Longitude, int Count)[] places =
        [
            ("Anchorage", "AK", 61.2181, -149.9003, 12), ("Fairbanks", "AK", 64.8378, -147.7164, 5), ("Juneau", "AK", 58.3019, -134.4197, 4),
            ("Seattle", "WA", 47.6062, -122.3321, 12), ("Spokane", "WA", 47.6588, -117.4260, 5), ("Miami", "FL", 25.7617, -80.1918, 1),
            ("Portland", "ME", 43.6591, -70.2568, 1), ("Tacoma", "WA", 0, 0, 3)
        ];
        var random = new Random(3);
        var number = 1;
        foreach (var place in places)
        for (var i = 0; i < place.Count; i++, number++)
        {
            var hasPlace = place.Latitude != 0;
            Assert.True(EquipmentManager.AddSite(new Sites
            {
                Name = $"{place.City} Clinic {i + 1}", FacilityName = "Example Health", Shortcode = $"S{number}", AddressLine1 = $"{number} Example Street",
                City = place.City, State = place.State, ZIP = "98101",
                Latitude = hasPlace ? place.Latitude + (i == 0 ? 0 : (random.NextDouble() - 0.5) * 0.5) : null,
                Longitude = hasPlace ? place.Longitude + (i == 0 ? 0 : (random.NextDouble() - 0.5) * 0.9) : null
            }));
            var id = EquipmentManager.GetSites().Single(s => s.Name == $"{place.City} Clinic {i + 1}").SiteID;
            if (number % 6 == 0) continue;   // no units: a grey pin
            Assert.True(EquipmentManager.AddUnit(new Units { SiteID = id, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = $"SN-{number}", Room = "1" }));
            var days = number % 4 switch { 0 => 400, 1 => 345, _ => 60 };
            Db.Execute("UPDATE Units SET LastTested = $d WHERE SerialNumber = $s",
                ("$d", DateTime.Today.AddDays(-days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$s", $"SN-{number}"));
        }
    }

    [AvaloniaFact]
    public async Task Screenshots_of_the_site_map()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("SiteMap")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        Motion.Override = true;
        try
        {
            AddSites();
            foreach (var theme in new[] { "Light", "Dark" })
            foreach (var darkTiles in new[] { false, true })
            {
                ThemeService.Apply(theme, colours);
                var map = new SiteMapViewModel(GlobalConfig.currentUser!, () => SiteMapViewModel.ReadInput(DateTime.Today), new FakeMapTiles(darkTiles),
                    new Geocoder(FakeOsmServer.Offline()));
                var window = SiteMapWindow.Show(map);
                var tiles = darkTiles ? "dark-tiles-" : string.Empty;
                (window.Width, window.Height) = (1296, 810);   // 90 % of a main window of 1440 x 900
                await Save(window, folder, tiles + "open", theme);
                if (darkTiles)
                {
                    window.Close();
                    continue;
                }

                var canvas = window.GetVisualDescendants().OfType<SiteMapCanvas>().Single();
                var (x, y) = map.Viewport.ScreenOf(61.2181, -149.9003, canvas.Bounds.Width, canvas.Bounds.Height);
                canvas.ZoomSmoothly(4.3, new Point(x, y));
                await Save(window, folder, "zoomed-in", theme);

                canvas.FitAll();
                map.IsMissingOpen = true;
                map.IsPlanningRoute = true;
                foreach (var choice in map.RouteChoices.Take(3)) choice.IsPicked = true;
                await Save(window, folder, "list-and-route", theme);
                map.IsPlanningRoute = false;

                map.StartAddLocationCommand.Execute(map.Missing[0]);
                await Settle();
                map.PlacingMarker = new GeoPoint(47.2529, -122.4443);
                await Save(window, folder, "placing", theme);
                map.SaveLocationCommand.Execute(null);
                await Save(window, folder, "placed-next", theme);

                // Smallest window, with and without the banner (the save above is taken back for the next theme).
                Assert.True(UndoJournal.Shared.UndoLast());
                map.IsMissingOpen = false;
                (window.Width, window.Height) = (720, 480);
                canvas.FitAll();
                await Save(window, folder, "smallest", theme);
                map.StartMovePinCommand.Execute(map.Pins.Single(p => p.Name == "Seattle Clinic 1"));
                await Save(window, folder, "smallest-move-pin", theme);
                window.Close();
            }
        }
        finally
        {
            SiteMapWindow.CloseAll();
            Motion.Override = null;
            UndoJournal.Shared.Clear();
            ThemeService.Apply(mode, colours);
            PageScreenshotTests.RestoreStyle();
            GlobalConfig.currentUser = null;
        }
    }
}
