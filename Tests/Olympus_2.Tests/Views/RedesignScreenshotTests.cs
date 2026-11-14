using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The redesign's screenshot pass: every main page with the demonstration data, at a desktop and a laptop size, in the dark and
/// the light theme. Set OLYMPUS_REDESIGN_SHOTS to an output folder and run this test to save the .png files; skipped otherwise.
/// </summary>
public class RedesignScreenshotTests
{
    private static readonly (int Width, int Height, string Name)[] Sizes = [(1920, 1080, "desktop"), (1366, 768, "laptop")];

    [AvaloniaFact]
    public void Screenshots_of_every_page_for_the_redesign_review()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_REDESIGN_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_REDESIGN_SHOTS to an output folder to run the screenshot pass.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
        DemoDataService.Add(new DateTime(2026, 11, 6));
        var current = UiScaleService.Settings.Theme;
        var failures = new List<string>();
        try
        {
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                foreach (var (name, page) in Pages())
                foreach (var (width, height, size) in Sizes)
                {
                    try
                    {
                        Save(page(), width, height, $"{theme} {size} {name}");
                    }
                    catch (Exception e) when (e is not Xunit.Sdk.XunitException)
                    {
                        failures.Add($"{theme} {size} {name}: {e.GetType().Name}: {e.Message}");
                    }
                }
            }
        }
        finally
        {
            ThemeService.Apply(current);
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

        void Save(Control content, int width, int height, string name)
        {
            var window = new Window { Width = width, Height = height, Content = content };
            window.Show();
            // The pages load their data off the UI thread: give the loads a moment to come back before the frame is taken.
            for (var i = 0; i < 6; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(120);
            }
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
            window.Close();
        }
    }

    /// <summary>Each page as the reader meets it, built fresh for every screenshot.</summary>
    private static IEnumerable<(string Name, Func<Control> Page)> Pages()
    {
        yield return ("01 Dashboard", () => new DashboardView { DataContext = new DashboardViewModel() });
        yield return ("02 Equipment Manager - sites", () => new EquipmentManagerView { DataContext = new EquipmentManagerViewModel() });
        yield return ("03 Equipment Manager - site open", () =>
        {
            var manager = new EquipmentManagerViewModel();
            manager.SelectSite(GroupedRows.Items(manager.SiteGroups).First().SiteID);
            manager.OpenSelectedSiteCommand.Execute(null);
            manager.SelectUnit(GroupedRows.Items(manager.UnitGroups).First().id);
            return new EquipmentManagerView { DataContext = manager };
        });
        yield return ("04 QC - all units", () => new QualityControlView { DataContext = Qc(single: false) });
        yield return ("05 QC - one unit", () => new QualityControlView { DataContext = Qc(single: true) });
        yield return ("06 Follow-ups", () =>
        {
            var followUps = new FollowUpsViewModel();
            followUps.Source.RowSelection!.SelectedIndex = 0;
            return new FollowUpsView { DataContext = followUps };
        });
        yield return ("07 Test Equipment", () => new TestEquipmentView { DataContext = new TestEquipmentViewModel() });
        yield return ("08 Shielding", () =>
        {
            var shielding = new ShieldingViewModel();
            GroupedRows.Select(shielding.Source, shielding.SiteGroups, _ => true);
            GroupedRows.Select(shielding.SourceUnit, shielding.UnitGroups, _ => true);
            shielding.SourceDesign.RowSelection!.SelectedIndex = 0;
            return new ShieldingView { DataContext = shielding };
        });
        yield return ("09 Dosimetry", () =>
        {
            var dosimetry = new DosimetryViewModel();
            dosimetry.SelectedSite = dosimetry.Sites.FirstOrDefault();
            dosimetry.Source.RowSelection!.SelectedIndex = 0;
            return new DosimetryView { DataContext = dosimetry };
        });
        yield return ("10 DICOM Viewer", () => new DicomViewerView { DataContext = new DicomViewerViewModel() });
        yield return ("11 Resources", () => new ResourceView { DataContext = new ResourceViewModel() });
        yield return ("12 Test Suites", () => new TestSuitesView { DataContext = new TestSuitesViewModel() });
        yield return ("13 Report Templates", () => new ReportTemplatesView { DataContext = new ReportTemplatesViewModel() });
        yield return ("14 Client Report Viewer", () => new ClientReportViewerView { DataContext = new ClientReportViewerViewModel() });
        yield return ("15 Administration", () => new AdminView { DataContext = new AdminViewModel() });
        yield return ("16 Settings", () => new SettingsView { DataContext = new SettingsViewModel() });
    }

    private static QualityControlViewModel Qc(bool single)
    {
        var qc = new QualityControlViewModel();
        qc.SelectedSite = qc.Sites.FirstOrDefault();
        if (single && qc.UnitChoices.Count > 1) qc.SelectedUnitChoice = qc.UnitChoices[1];
        return qc;
    }
}
