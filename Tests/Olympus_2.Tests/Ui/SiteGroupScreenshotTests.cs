using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>Pictures of nested site groups (Q31) for the visual review: OLYMPUS_UI_SHOTS is the output folder.</summary>
public sealed class SiteGroupScreenshotTests
{
    private static void Settle()
    {
        for (var i = 0; i < 15; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    private static void Shoot(Control control, string folder, string name, string theme, double width = 1400, double height = 860, Action? act = null)
    {
        var window = new Window { Width = width, Height = height, Content = control };
        window.Show();
        _shown = window;
        Settle();
        act?.Invoke();
        Settle();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
        window.Content = null;
        window.Close();
    }

    [AvaloniaFact]
    public void Screenshots_of_the_site_groups()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("SiteGroups")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        var serial = 1000;
        int Site(string name, string city, params int?[] testedDaysAgo)
        {
            Assert.True(EquipmentManager.AddSite(new Sites { Name = name, FacilityName = name, Shortcode = name.Replace(" ", "")[^4..], AddressLine1 = "1 Example Street", ZIP = "12201", City = city, State = "NY" }));
            var id = EquipmentManager.GetSites().Single(s => s.Name == name).SiteID;
            foreach (var days in testedDaysAgo)
            {
                var unit = new Units { SiteID = id, Modality = serial % 2 == 0 ? Modalities.CT : Modalities.MRI, Make = "GE", Model = "Revolution", SerialNumber = $"SN-{serial++}", Room = $"{serial % 9 + 1}" };
                Assert.True(EquipmentManager.AddUnit(unit));
                if (days is { } d) Db.Execute("UPDATE Units SET LastTested = $d WHERE SerialNumber = $s", ("$d", DateTime.Today.AddDays(-d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$s", unit.SerialNumber));
            }

            Db.Execute("""
                INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate, SignedBy, SignedCredentials, Physicist)
                SELECT ID, 'CT', LastTested, 'Complete', 'Pass', LastTested, 'A. Example', 'DABR', 'A. Example' FROM Units WHERE SiteID = $s AND LastTested IS NOT NULL
                """, ("$s", id));
            return id!.Value;
        }

        try
        {
            var health = HealthSystems.Save(null, "Lakeside Health", "Annual meeting in March", [Site("Lakeside Head Office Imaging", "Albany", 40, 100)], null, "Health system");
            var north = HealthSystems.Save(null, "North Region", null, [Site("Adirondack Medical Center", "Saranac Lake", 30, 60, 900), Site("Glens Falls Clinic", "Glens Falls", 20, 350)], health, "Region");
            HealthSystems.Save(null, "Mountain District", "Visits only from May to October", [Site("Lake Placid Clinic", "Lake Placid", 800, 10), Site("Tupper Lake Imaging", "Tupper Lake", 15)], north, "District");
            HealthSystems.Save(null, "South Region", null, [Site("Hudson Hospital", "Hudson", 10, 20, 30, 355), Site("Kingston Imaging", "Kingston", 45)], health, "Region");
            HealthSystems.Save(null, "Riverbend Network", null, [Site("Riverbend Clinic", "Troy", 30)], null, "Network");
            // One failed test in the Mountain District: each level above it names the open follow-up.
            Db.Execute("""
                INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate)
                SELECT s.ID, 'noise', 'Image noise', 'Major', $d FROM TestSessions s JOIN Units u ON u.ID = s.UnitID JOIN Sites t ON t.ID = u.SiteID WHERE t.SiteName = 'Lake Placid Clinic' ORDER BY s.ID LIMIT 1
                """, ("$d", DateTime.Today.AddDays(-10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            for (var i = 1; i <= 9; i++) Site($"Harbor Dental {i}", "Buffalo", 50 + i);

            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);
                foreach (var name in new[] { "Lakeside Health", "North Region", "Mountain District" })
                {
                    var page = new HealthSystemsViewModel();
                    page.Selected = page.Systems.Single(s => s.Name == name);
                    Shoot(new HealthSystemsView { DataContext = page }, folder, "Groups-page-" + page.Selected.Level, theme);
                }

                var delete = new HealthSystemsViewModel();
                delete.Selected = delete.Systems.Single(s => s.Name == "North Region");
                Shoot(new HealthSystemsView { DataContext = delete }, folder, "Groups-delete", theme, act: () => delete.DeleteSystemCommand.Execute(null));
                Shoot(new HealthSystemEditorView { DataContext = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(north)) }, folder, "Groups-editor", theme, 1000, 900);
                var assign = new AssignSitesViewModel(new DialogManager(), north);
                assign.Sites.Search = "harbor";
                foreach (var site in assign.Sites.Shown.Take(4)) site.IsTicked = true;
                Shoot(new AssignSitesView { DataContext = assign }, folder, "Groups-assign", theme, 1000, 860);

                var workspace = new SiteWorkspaceViewModel { IsSitePickerOpen = true };
                workspace.GroupChoice.Selected = workspace.GroupChoice.Options.Single(o => o.Label == "North Region");
                workspace.IsSitePickerOpen = true;
                Shoot(new SiteWorkspaceView { DataContext = workspace }, folder, "Groups-site-picker", theme, 1500, 900, () =>
                {
                    var view = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants((Avalonia.Visual)Window()!).OfType<SiteGroupBox>().First(b => b.IsEffectivelyVisible);
                    Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<ComboBox>().First().IsDropDownOpen = true;
                });
                workspace.IsSitePickerOpen = false;
                Shoot(new SiteWorkspaceView { DataContext = workspace }, folder, "Groups-workspace-tree", theme, 1500, 900);

                var register = new EquipmentManagerViewModel();
                foreach (var column in register.Register!.Columns.Where(c => c.Key is "HealthSystem")) column.IsVisible = true;
                register.Register.Filters.Chip(SiteGroupFilter.Key)!.Value = HealthSystemTree.Read().Find(north)!.Key;
                Shoot(new EquipmentManagerView { DataContext = register }, folder, "Groups-register", theme, 1500, 900);

                var dashboard = new DashboardViewModel();
                dashboard.GroupChoice.Key = HealthSystemTree.Read().Find(north)!.Key;
                Shoot(new DashboardView { DataContext = dashboard }, folder, "Groups-dashboard", theme, 1700, 1000);
                var messages = new Olympus_2.ViewModels.Messages.MessagesViewModel();
                messages.GroupChoice.Key = HealthSystemTree.Read().Find(north)!.Key;
                Shoot(new Olympus_2.Views.Messages.MessagesView { DataContext = messages }, folder, "Groups-messages", theme, 1500, 900);
                var library = new ResourceViewModel();
                library.Library.GroupChoice.Key = HealthSystemTree.Read().Find(north)!.Key;
                Shoot(new ResourceView { DataContext = library }, folder, "Groups-library", theme, 1500, 900);
                var plan = new WeekPlanViewModel(new DialogManager(), WeekPlanInput.Read(GlobalConfig.currentUser!, DateTime.Today));
                plan.GroupChoice.Key = HealthSystemTree.Read().Find(north)!.Key;
                Shoot(new WeekPlanView { DataContext = plan }, folder, "Groups-plan-week", theme, 1100, 860);
                var billing = new BillingExportViewModel(new DialogManager(), DateTime.Today);
                billing.GroupChoice.Use(HealthSystemTree.Read());
                billing.GroupChoice.Key = HealthSystemTree.Read().Find(north)!.Key;
                Shoot(new BillingExportView { DataContext = billing }, folder, "Groups-billing", theme, 900, 600);
                var finding = new SharedFindingViewModel(new DialogManager(), SitesAndUnits.Read());
                finding.GroupChoice.Use(HealthSystemTree.Read());
                finding.GroupChoice.Key = HealthSystemTree.Read().Find(north)!.Key;
                Shoot(new SharedFindingView { DataContext = finding }, folder, "Groups-shared-finding", theme, 1100, 900);
                var map = new SiteMapViewModel(new DialogManager(), GlobalConfig.currentUser!, () => SiteMapViewModel.ReadInput(DateTime.Today), Olympus_2.Services.Maps.NoMapTiles.Instance,
                    new Olympus_2.Services.Maps.Geocoder(Maps.FakeOsmServer.Offline()));
                map.GroupChoice.Key = HealthSystemTree.Read().Find(north)!.Key;
                Shoot(new SiteMapView { DataContext = map }, folder, "Groups-site-map", theme, 1300, 900);
            }

            var pdf = HealthSystemSummary.Read(health, AnnualPeriod.LastTwelveMonths(DateTime.Today), DateTime.Now)!.ToPdf();
            using var reader = new PdfRenderer(pdf, 1000, 1400);
            for (var i = 0; i < Math.Min(reader.PageCount, 3); i++)
            {
                var sheet = reader.RenderPage(i);
                var pin = System.Runtime.InteropServices.GCHandle.Alloc(sheet.Bgra, System.Runtime.InteropServices.GCHandleType.Pinned);
                using var bitmap = new Bitmap(Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque, pin.AddrOfPinnedObject(), new Avalonia.PixelSize(sheet.Width, sheet.Height), new Avalonia.Vector(96, 96), sheet.Width * 4);
                pin.Free();
                bitmap.Save(Path.Combine(folder, $"Groups-summary-pdf-{i + 1}.png"), new PngBitmapEncoderOptions());
            }
        }
        finally
        {
            ThemeService.Apply(mode, colours);
            PageScreenshotTests.RestoreStyle();
            GlobalConfig.currentUser = null;
        }
    }

    private static Window? _shown;
    private static Window? Window() => _shown;
}
