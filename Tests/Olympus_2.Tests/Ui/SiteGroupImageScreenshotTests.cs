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
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using SkiaSharp;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>Screenshots of the pictures of the site groups (D378) in each place that shows a group, for the visual review: OLYMPUS_UI_SHOTS is the output folder.</summary>
public sealed class SiteGroupImageScreenshotTests
{
    [AvaloniaFact]
    public void Screenshots_of_the_pictures_of_the_site_groups()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("SiteGroupImages")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        var serial = 1000;
        int Site(string name, string city, params int[] testedDaysAgo)
        {
            Assert.True(EquipmentManager.AddSite(new Sites { Name = name, FacilityName = name, Shortcode = $"S{serial}", AddressLine1 = "1 Example Street", ZIP = "12201", City = city, State = "NY" }));
            var id = EquipmentManager.GetSites().Single(s => s.Name == name).SiteID!.Value;
            foreach (var days in testedDaysAgo)
            {
                var unit = new Units { SiteID = id, Modality = serial % 2 == 0 ? Modalities.CT : Modalities.MRI, Make = "GE", Model = "Revolution", SerialNumber = $"SN-{serial++}", Room = $"{serial % 9 + 1}" };
                Assert.True(EquipmentManager.AddUnit(unit));
                Db.Execute("UPDATE Units SET LastTested = $d WHERE SerialNumber = $s", ("$d", DateTime.Today.AddDays(-days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$s", unit.SerialNumber));
            }

            return id;
        }

        try
        {
            // Lakeside Health: 6 sites, 14 units, 3 overdue. North Region: 4 sites, 2 overdue. Mountain District: 2 sites, 1 overdue.
            var health = HealthSystems.Save(null, "Lakeside Health", null, [Site("Lakeside Head Office Imaging", "Albany", 40, 100)], null, "Health system");
            var north = HealthSystems.Save(null, "North Region", null, [Site("Adirondack Medical Center", "Saranac Lake", 30, 60, 900), Site("Glens Falls Clinic", "Glens Falls", 20, 350)], health, "Region");
            HealthSystems.Save(null, "Mountain District", null, [Site("Lake Placid Clinic", "Lake Placid", 800, 10), Site("Tupper Lake Imaging", "Tupper Lake", 15)], north, "District");
            HealthSystems.Save(null, "South Region", null, [Site("Hudson Hospital", "Hudson", 10, 20, 30, 700)], health, "Region");
            var river = HealthSystems.Save(null, "Riverbend Network", null, [Site("Riverbend Clinic", "Troy", 30)], null, "Network");
            var loose = Site("Harbor Dental", "Buffalo", 50);
            // A dark logo on no background, a wide one, and a light one; South Region has none.
            SiteGroupImages.Set(health, SiteGroupPicture.Make(TestPictures.Disc(SKColors.Black, 400, 400), "dark.png"));
            SiteGroupImages.Set(north, SiteGroupPicture.Make(TestPictures.Disc(SKColors.SeaGreen, 600, 200), "wide.png"));
            SiteGroupImages.Set(river, SiteGroupPicture.Make(TestPictures.Draw(300, 300, c => c.Clear(SKColors.Gold)), "gold.png"));
            SiteWorkspaceViewStore.SaveSiteGroupsFirst(true);

            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);
                var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
                home.GoToSiteWorkspaceCommand.Execute(null);
                home.Tour.IsOffered = false;
                var page = (SiteWorkspaceViewModel)home.CurrentView!;
                var window = new Window { Width = 1440, Height = 900, Content = new HomeView { DataContext = home } };
                window.Show();
                void Shoot(string name)
                {
                    for (var i = 0; i < 15; i++)
                    {
                        Dispatcher.UIThread.RunJobs();
                        Thread.Sleep(40);
                    }

                    using var frame = window.CaptureRenderedFrame();
                    frame!.Save(Path.Combine(folder, $"GroupPictures-{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
                }

                void Open(string group) => page.Nodes.Single(n => n.IsSiteGroup && n.Title == group).OpenCommand!.Execute(null);
                page.Show(loose);
                page.TreePath[0].Open!.Execute(null);
                Shoot("1-tree-top");
                Open("Lakeside Health");
                Open("North Region");
                Shoot("2-tree-region");
                page.GoUpOneGroupCommand.Execute(null);
                page.IsTreeCollapsed = true;
                Shoot("3-rail");
                page.IsTreeCollapsed = false;
                page.TreePath[0].Open!.Execute(null);
                page.ShowAllSites();
                Shoot("4-cards-top");
                page.GroupCards[0].Open.Execute(null);
                Shoot("5-cards-group");
                window.GetVisualDescendants().OfType<SiteGroupBox>().First(x => x.IsEffectivelyVisible).GetVisualDescendants().OfType<ComboBox>().First().IsDropDownOpen = true;
                Shoot("6-filter-box");
                home.GoToHealthSystemsCommand.Execute(null);
                Shoot("7-site-groups");
                window.Content = new HealthSystemEditorView { DataContext = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(north)) };
                Shoot("8-dialog");
                window.Content = new HealthSystemEditorView { DataContext = new HealthSystemEditorViewModel(new DialogManager(), null) };
                Shoot("9-dialog-new");
                window.Content = null;
                window.Close();
            }
        }
        finally
        {
            ThemeService.Apply(mode, colours);
            PageScreenshotTests.RestoreStyle();
            GlobalConfig.currentUser = null;
        }
    }
}
