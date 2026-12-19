using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Ui;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>Opt-in headless screenshots for the redesigned Shielding CAD editor, inline Test Suites override diff, and Dashboard Insights view.</summary>
public sealed class RedesignVisualCheckTests
{
    [AvaloniaFact]
    public async Task Screenshots_of_redesigned_editor_override_diff_and_insights()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;

        try
        {
            PageScreenshotTests.ApplyShotStyle();
            ThemeService.Apply("Dark");

            // 1. Shielding Design Editor CAD layout (Selected + Room & Workload)
            var (site, unit) = db.AddSiteAndUnit("Cedar Ridge Imaging", "CR-CT-01");
            var shielding = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager())
            {
                Name = "CT Room 204 — NCRP 147",
                DesignType = "Initial design",
                Status = "Draft"
            };
            var wallA = new FloorplanWall { Name = "Wall A · Primary", X1 = 0, Y1 = 0, X2 = 6, Y2 = 0 };
            var wallB = new FloorplanWall { Name = "Wall B · Control", X1 = 0, Y1 = 0, X2 = 0, Y2 = 5 };
            var wallC = new FloorplanWall { Name = "Wall C · Corridor", X1 = 6, Y1 = 0, X2 = 6, Y2 = 5 };
            shielding.Floorplan.Walls.Add(wallA);
            shielding.Floorplan.Walls.Add(wallB);
            shielding.Floorplan.Walls.Add(wallC);
            shielding.Floorplan.Sources.Add(new FloorplanSource { Label = "CT Isocenter", X = 3, Y = 2.5 });
            shielding.SelectedFloorplanItem = wallA;

            var shieldingWindow = new Window { Width = 1920, Height = 1080, Content = new ShieldingDesignEditorView { DataContext = shielding } };
            shieldingWindow.Show();
            PageScreenshotTests.Settle();
            SaveFrame(shieldingWindow, Path.Combine(folder, "redesign-shielding-cad-selected.png"));

            shielding.ShowRoomInspectorCommand.Execute(null);
            PageScreenshotTests.Settle();
            SaveFrame(shieldingWindow, Path.Combine(folder, "redesign-shielding-cad-room.png"));
            shieldingWindow.Close();

            // 2. Test Suites inline manufacturer override diff (CHG-013)
            var ct = SuiteManager.GetSuites().First(s => s.Modality == "CT");
            if (SuiteManager.GetDraft(ct.Id) is { } oldDraft) SuiteManager.DeleteDraft(oldDraft.Id);
            SuiteManager.CreateDraft(ct.Id, SuiteManager.GetLatestPublished(ct.Id)?.Id);
            using var suites = new TestSuitesViewModel();
            suites.List.SelectedSuite = suites.List.Suites.First(s => s.Id == ct.Id);
            var draft = suites.Draft!;
            var firstTest = draft.Definition.Tests.First();
            var overrideLayer = new OverrideLayer
            {
                Make = "GE",
                Model = "Revolution Apex",
                Ops =
                [
                    new OverrideOp
                    {
                        Op = OverrideOp.Patch,
                        Id = firstTest.Id,
                        Set = new JsonObject { ["limits"] = new JsonObject { ["max"] = "4" } }
                    }
                ]
            };
            draft.Definition.Overrides.Add(overrideLayer);
            suites.Scope!.Layers.Add(overrideLayer);
            await suites.OpenSuiteCommand.ExecuteAsync(null);
            PageScreenshotTests.Settle();
            suites.SelectedViewingScope = suites.ViewingScopes.First(v => !v.IsBase);
            suites.Scope.SelectedTest = suites.Scope.Tests.First(t => t.Test.Id == firstTest.Id);

            var suitesWindow = new Window { Width = 1920, Height = 1080, Content = new TestSuitesView { DataContext = suites } };
            suitesWindow.Show();
            PageScreenshotTests.Settle();
            SaveFrame(suitesWindow, Path.Combine(folder, "redesign-suites-override-diff.png"));
            suitesWindow.Close();

            // 3. Dashboard Insights tab
            var dashboard = new DashboardViewModel();
            var dashWindow = new Window { Width = 1920, Height = 1080, Content = new DashboardView { DataContext = dashboard } };
            dashWindow.Show();
            PageScreenshotTests.Settle();
            dashboard.ShowInsightsSectionCommand.Execute(null);
            PageScreenshotTests.Settle();
            SaveFrame(dashWindow, Path.Combine(folder, "redesign-dashboard-insights.png"));
            dashWindow.Close();
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }
    }

    private static void SaveFrame(Window window, string path)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(path, new PngBitmapEncoderOptions());
    }
}
