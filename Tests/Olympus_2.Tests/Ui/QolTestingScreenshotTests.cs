using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using static Olympus_2.Tests.TestSupport.TestUsers;
using DialogManager = ShadUI.DialogManager;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of the QoL testing group (C1): unit features, measurement uncertainty and the calculators drawer in the testing
/// dialog, the same finding on several units, the part change card, and Sort Photos. Set OLYMPUS_UI_SHOTS to an output folder to save the
/// .png files (skipped otherwise); OLYMPUS_UI_SHOTS_ONLY must name "QolTesting" (or be empty).
/// </summary>
public sealed class QolTestingScreenshotTests
{
    private static async Task Settle()
    {
        for (var i = 0; i < 15; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(40, TestContext.Current.CancellationToken);   // awaited, so timers fire
        }
    }

    private static SuiteTest Test(string id, string section, string name, string unit, string? max, string? min = null, string readings = "1") => new()
    {
        Id = id, Section = section, Name = name, Kind = SuiteTest.Numeric, Formula = "{x.average}", ResultUnit = unit, Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Measured", Unit = unit, Readings = readings } },
        Limits = max is null ? null : new SuiteLimits { Max = max, Min = min }
    };

    private static TestSessionEditorViewModel Editor(Sites site, Units unit)
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                Test("kvp", "Generator", "kVp Accuracy", "kVp", "84", "76", "3"), Test("out", "Generator", "Output at 1 m", "mGy", "6"), Test("hvl", "Generator", "Half-Value Layer", "mm Al", null),
                Test("large", "Generator", "Large Focal Spot Resolution", "lp/mm", null), Test("tomo", "Tomosynthesis", "Tomosynthesis Slice Thickness", "mm", null)
            }
        };
        var suites = SuiteManager.GetSuiteByModality("CT")!;
        var version = SuiteManager.CreateDraft(suites.Id, null, true);
        SuiteManager.SaveDraft(version.Id, definition);
        var attributes = UnitFeatures.Apply(UnitAttributeReader.ValuesFor(unit), unit, definition);
        var assignment = new SuiteAssignment(new SuiteVersion { Id = version.Id, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" }, AssignmentSources.Default, null, null, null,
            new TestSuite { Name = "Survey" }, SuiteResolver.Resolve(definition, null, null, attributes),
            UnitAttributeReader.ToSnapshot(attributes, UnitAttributeReader.UsedKeys(definition)));
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", DateTime.Today, "Physicist", assignment);
        return new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session);
    }

    [AvaloniaFact]
    public async Task Screenshots_of_the_testing_group()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("QolTesting")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        var (db, site, unit) = Setup();
        using var temp = new TempFolder();
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            CalendarTaskRepository.EnsureTables();
            unit.SerialNumber = "SYN-DEVICE";
            unit.SoftwareVersion = "VA50A";
            unit.TubeSerial = "T-4411";
            unit.Features = "dualFocus=no;tomosynthesis=no";
            EquipmentManager.EditUnit(unit);
            foreach (var (model, room) in new[] { ("Somatom Force", "2"), ("Somatom Drive", "3") })
                EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = unit.Modality, Make = "Siemens", Model = model, Room = room, SerialNumber = "SN-" + room });
            InstrumentManager.Save(new TestInstrument { Name = "Dose meter 1", CalibrationDate = DateTime.Today.AddMonths(-2), CalibrationDue = DateTime.Today.AddYears(1), CalibrationUncertainty = "kVp=1.5%;mGy=5%", UncertaintyCoverage = 2 });
            DevicePartTags.Save("Olympus Synthetic", null, "0019,1010");
            var seriesId = await PartChangeTests.Save(unit.id!.Value, "VA60A", "T-5520");
            unit = EquipmentManager.GetUnit(unit.id!.Value)!;
            var instrument = InstrumentManager.GetInstruments().Single();

            var day = new DateTime(2026, 12, 10);
            var sessionId = SortPhotosTests.Session(unit);
            SortPhotosTests.WasOpen(sessionId, "kvp", day.AddHours(9), 30);
            SortPhotosTests.WasOpen(sessionId, "hvl", day.AddHours(9.5), 30);
            SortPhotosTests.WritePhoto(temp.Path, "IMG_2041.jpg", day.AddHours(9.1), SkiaSharp.SKColors.SteelBlue);
            SortPhotosTests.WritePhoto(temp.Path, "IMG_2042.jpg", day.AddHours(9.3), SkiaSharp.SKColors.SeaGreen);
            SortPhotosTests.WritePhoto(temp.Path, "IMG_2043.jpg", day.AddHours(9.7), SkiaSharp.SKColors.IndianRed);
            SortPhotosTests.WritePhoto(temp.Path, "IMG_2050.jpg", day.AddHours(13), SkiaSharp.SKColors.Goldenrod);

            var finding = TestIssues.OpenForUnits(new SharedFinding("Table cover cracked at the gantry end", TestIssues.Major, "Siemens service"),
                EquipmentManager.GetUnits().Select(u => u.id!.Value).ToList(), null, DateTime.UtcNow);

            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);

                var editor = Editor(site, unit);
                editor.SessionEquipment.Instruments.Single(i => i.Instrument?.Name == "Dose meter 1").IsSelected = true;
                foreach (var (reading, value) in editor.Tests[0].Inputs[0].Readings.Zip(new[] { "84.4", "84.9", "84.6" })) reading.Value = value;
                editor.Tests[1].Inputs[0].Value = "5.2";
                var window = new Window { Width = 2133, Height = 1200, Content = new TestSessionEditorView { DataContext = editor } };
                window.Show();
                editor.SelectedTabIndex = TestSessionEditorViewModel.TestsTab;
                await Settle();
                Save(window, folder, "C1-testing-dialog", theme);
                editor.ShowMissingFeatureTests = true;
                editor.ReadingFocused(editor.Tests[2].Inputs[0].Readings[0]);
                editor.IsCalculatorsOpen = true;
                var calculator = editor.Calculators!.Selected;   // inverse square, filled in
                foreach (var (field, text) in calculator.Fields.Zip(["5.2", "75", "100"])) field.Text = text;
                await Settle();
                Assert.True(calculator.HasResults);
                Save(window, folder, "C1-testing-calculators", theme);
                editor.IsCalculatorsOpen = false;
                editor.OpenUnitFeaturesCommand.Execute(null);
                await Settle();
                Save(window, folder, "C1-unit-features-dialog", theme);
                window.Close();

                // A reading in a test that does not apply: the line above the tabs and Unit Features name it.
                var warned = Editor(site, unit);
                warned.Tests[3].Inputs[0].Readings[0].Value = "3.4";
                var warnedWindow = new Window { Width = 2133, Height = 1200, Content = new TestSessionEditorView { DataContext = warned } };
                warnedWindow.Show();
                await Settle();
                Save(warnedWindow, folder, "C1-missing-feature-readings", theme);
                warned.OpenUnitFeaturesCommand.Execute(null);
                await Settle();
                Save(warnedWindow, folder, "C1-unit-features-warning", theme);
                warnedWindow.Close();

                var images = Editor(site, unit);
                var imagesWindow = new Window { Width = 2133, Height = 1200, Content = new TestSessionEditorView { DataContext = images } };
                imagesWindow.Show();
                Assert.True(images.EnsureSessionSaved());
                ImageSeriesManager.LinkSession(seriesId, Db.Query("SELECT MAX(ID) FROM TestSessions", r => r.GetInt32(0)).Single(), ["kvp"], null);
                images.RefreshImages();
                images.SelectedTabIndex = TestSessionEditorViewModel.ImagesTab;
                await Settle();
                Assert.True(images.PartNotice.HasChanges);
                Save(imagesWindow, folder, "C1-images-part-change", theme);
                imagesWindow.Close();

                await Shoot(new UnitEditorView { DataContext = new UnitEditorViewModel(new DialogManager(), site, unit) }, folder, "C1-unit-editor", theme, 1300, 1400);
                var equipment = new Window { Width = 1300, Height = 1400, Content = new InstrumentEditorView { DataContext = new InstrumentEditorViewModel(new DialogManager(), instrument) } };
                equipment.Show();
                await Settle();
                equipment.GetVisualDescendants().OfType<TextBox>().Last(t => t.IsEffectivelyVisible).BringIntoView();
                await Settle();
                Save(equipment, folder, "C1-instrument-editor", theme);
                equipment.Close();
                await Shoot(new SharedFindingView { DataContext = new SharedFindingViewModel(new DialogManager(), SitesAndUnits.Read(), siteId: site.SiteID) { Title = "Table cover cracked" } },
                    folder, "C1-shared-finding", theme);

                var page = new FollowUpsViewModel();
                var followUps = new Window { Width = 2133, Height = 1200, Content = new FollowUpsView { DataContext = page } };
                followUps.Show();
                page.Selected = page.Items.First(r => r.Issue.Id == finding[0]);
                await Settle();
                Save(followUps, folder, "C1-follow-ups", theme);
                followUps.Close();

                var workspace = new SiteWorkspaceViewModel();
                workspace.Show(site.SiteID!.Value, unit.id, WorkspaceTabKind.Overview);
                await Shoot(new SiteWorkspaceView { DataContext = workspace }, folder, "C1-workspace-part-change", theme, 2133, 1200);
                var visits = new SiteWorkspaceViewModel();
                visits.Show(site.SiteID!.Value, null, WorkspaceTabKind.Visits);
                var visitWindow = new Window { Width = 2133, Height = 1200, Content = new SiteWorkspaceView { DataContext = visits } };
                visitWindow.Show();
                await Settle();
                visits.SelectedRow = visits.Rows.First();
                await Settle();
                Save(visitWindow, folder, "C1-workspace-visit", theme);
                visitWindow.Close();

                var admin = new AdminViewModel { SelectedTab = AdminViewModel.PracticeTab };
                var adminWindow = new Window { Width = 1600, Height = 1200, Content = new AdminView { DataContext = admin } };
                adminWindow.Show();
                await Settle();
                adminWindow.GetVisualDescendants().OfType<DevicePartFieldsCard>().First().BringIntoView();
                await Settle();
                Save(adminWindow, folder, "C1-admin-part-fields", theme);
                adminWindow.Close();

                var sort = new SortPhotosViewModel(new DialogManager(), site.Name!, VisitTests.Read(site.SiteID!.Value, day));
                await Shoot(new SortPhotosView { DataContext = sort }, folder, "C1-sort-photos-empty", theme, 1200, 700);
                await sort.AddAsync([temp.Path]);
                await Shoot(new SortPhotosView { DataContext = sort }, folder, "C1-sort-photos", theme, 1200, 1000);

                var survey = new SiteSurveyViewModel(new DialogManager(), site);
                survey.FinishCommand.Execute(null);
                await Shoot(new SiteSurveyView { DataContext = survey }, folder, "C1-visit-finish", theme, 2133, 1200);
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            db.Dispose();
        }
    }

    private static async Task Shoot(Control control, string folder, string name, string theme, double width = 1000, double height = 800)
    {
        var window = new Window { Width = width, Height = height, Content = control };
        window.Show();
        await Settle();
        Save(window, folder, name, theme);
        window.Close();
    }

    private static void Save(Window window, string folder, string name, string theme)
    {
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
    }
}
