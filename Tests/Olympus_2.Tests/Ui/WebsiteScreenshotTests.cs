using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Suites.Practice;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using DialogManager = ShadUI.DialogManager;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// The pictures of the marketing website (<c>website/img</c>): the signed-in app in the dark theme and the default style, on the
/// demonstration data only (made-up sites, never a practice's own database). Set OLYMPUS_WEBSITE_SHOTS to an output folder to save
/// the .png files (skipped otherwise); <c>website/make-images.ps1</c> runs this and makes the site's files.
/// </summary>
public sealed class WebsiteScreenshotTests
{
    private static void Settle()
    {
        for (var i = 0; i < 20; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    private static void Save(Window window, string folder, string name)
    {
        Settle();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
    }

    [AvaloniaFact]
    public void Pictures_of_the_app_for_the_website()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_WEBSITE_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_WEBSITE_SHOTS to an output folder to take the pictures.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        using (var connection = Db.Open())
            Db.Execute(connection, "UPDATE Users SET FirstName = 'Alex', LastName = 'Morgan' WHERE Username = 'Admin'");
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        DemoDataService.Add(DateTime.Today, includeImages: false);
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            ThemeService.Apply("Dark");
            var site = EquipmentManager.GetSites().Single(s => s.Name == DemoDataService.MainSite);
            var units = EquipmentManager.GetUnits().Where(u => u.SiteID == site.SiteID).ToList();

            HomeViewModel? home = null;
            PageFactory? factory = null;
            factory = new PageFactory(name => name switch
            {
                ApplicationPageNames.Login => new LoginViewModel(),
                ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
                _ => PageScreenshotTests.Create(name)
            });
            var main = new MainViewModel(factory);
            main.LoginCommand.Execute(new[] { "Admin", "Admin" });
            // The wide layout for computers, the narrow one for the phone crops.
            foreach (var (size, width, height) in new[] { ("", 2240.0, 1400.0), ("-narrow", 1700.0, 1400.0) })
            {
                var window = new Window { Width = width, Height = height, DataContext = main, Content = new HomeView { DataContext = home } };
                window.Show();
                Settle();
                if (size.Length > 0) window.SetRenderScaling(2);
                home!.Tour.IsOffered = false;
                home.OpenSiteWorkspace(site.SiteID!.Value, null);
                Save(window, folder, $"site-workspace{size}");
                var ct = units.First(u => u.Modality == Modalities.CT);
                home.OpenSiteWorkspace(SiteWorkspaceRequest.Unit(site.SiteID!.Value, ct.id!.Value, WorkspaceTabKind.Performance));
                Save(window, folder, $"unit-performance{size}");
                window.Close();
            }

            // A test in progress, in Focus mode: the X-ray room practice suite with demonstration readings, its results against their limits.
            var room = units.First(u => u.Modality == Modalities.XRayRoom);
            var definition = PracticeHarness.ReadSuite("xray", "xray-room.olympus-suite.json");
            TestSessionEditorViewModel.ChartLayoutSource = _ => PracticeHarness.ReadTemplate("xray", "radiographic.olympus-template.json").Layout!;
            var resolved = SuiteResolver.Resolve(definition, room.Make, room.Model, UnitAttributeReader.ValuesFor(room));
            var assignment = new SuiteAssignment(new SuiteVersion { Id = 0 }, null, "website", resolved.Make, resolved.Model, null,
                SuiteManager.GetSuiteByModality(Modalities.XRayRoom), resolved, null);
            var session = TestSessionFactory.NewFromSuite(room.id!.Value, Modalities.XRayRoom, TestSession.TestTypes[0], DateTime.Today, null, assignment);
            session.Physicist = admin.DisplayName;
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, room, resolved, session);
            foreach (var page in editor.InputPages) page.Replace(PageDemoData.Fill(page.Definition));
            var test = new Window { Width = 1800, Height = 900, DataContext = main, Content = new TestSessionEditorView { DataContext = editor } };
            test.Show();
            var panel = editor.FocusModePanel;
            panel.IsTablePages = true;
            panel.LiveResult = true;
            editor.IsFocusMode = true;
            test.SetRenderScaling(2);
            Save(test, folder, "test-readings");
            editor.IsFocusMode = false;
            test.Close();
        }
        finally
        {
            TestSessionEditorViewModel.ChartLayoutSource = TestSessionEditorViewModel.DefaultChartLayout;
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }
    }
}
