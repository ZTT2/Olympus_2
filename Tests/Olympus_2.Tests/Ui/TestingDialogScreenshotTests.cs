using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using DialogManager = ShadUI.DialogManager;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of the testing screen's Data Entry tab at the laptop size: an AEC-like page with a phantom text column
/// (items 26 and 8: text boxes grow with the width) and the report preview with its zoom bar (item 22). Set OLYMPUS_UI_SHOTS to an
/// output folder to save the .png files (skipped otherwise); OLYMPUS_UI_SHOTS_ONLY must name "TestingDialog" (or be empty).
/// </summary>
public sealed class TestingDialogScreenshotTests
{
    private static void Settle()
    {
        for (var i = 0; i < 15; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    [AvaloniaFact]
    public void Screenshots_of_the_testing_screen()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("TestingDialog")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        // An AEC-like page: a phantom text column beside readings (the demonstration data's suites have no input pages).
        var page = new SuitePage
        {
            Id = "aec", Name = "AEC wall", Test = "a",
            Tables = { new() { Id = "t", Label = "AEC readings", Rows = new() { Labels = new() { "1", "2", "3" } },
                Columns = { new() { Id = "phantom", Label = "Phantom", Kind = PageColumn.Text }, new() { Id = "kv", Label = "kV", Unit = "kV" },
                    new() { Id = "mas", Label = "mAs", Unit = "mAs" }, new() { Id = "dose", Label = "Dose", Unit = "µGy" } } } },
            Cells = { new() { Id = "detector", Label = "Detector", Kind = PageColumn.Text } }
        };
        var suite = new ResolvedSuite { Pages = new[] { page }, Tests = new[] {
            new ResolvedTest(new SuiteTest { Id = "a", Name = "AEC reproducibility", Formula = "{data.aec.t.dose.1}" }, ResolvedOrigin.Base) } };
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);
                var session = new TestSession { UnitType = "CT", TestDate = new DateTime(2026, 10, 1), Results = new() { new() { TestId = "a", Method = "formula" } } };
                var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, suite, session);
                var window = new Window { Width = 2133, Height = 1200, Content = new TestSessionEditorView { DataContext = editor } };
                window.Show();
                Settle();
                var table = editor.InputPages[0].Tables[0];
                table.Rows[0].Cells[0].Text = "11\" x 10\" Cu";
                table.Rows[1].Cells[0].Text = "Acrylic 20 cm with 1 mm Cu filter";
                editor.SelectedTabIndex = TestSessionEditorViewModel.TestsTab;
                editor.SelectDataEntryCommand.Execute(null);
                Settle();
                Save(window, folder, "TestingDialog-dataentry", theme);
                editor.IsReportPreviewShown = true;
                Settle();
                Save(window, folder, "TestingDialog-preview", theme);
                window.Close();
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
        }
    }

    private static void Save(Window window, string folder, string name, string theme)
    {
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"{name}-{theme.ToLowerInvariant()}-laptop.png"), new PngBitmapEncoderOptions());
    }
}
