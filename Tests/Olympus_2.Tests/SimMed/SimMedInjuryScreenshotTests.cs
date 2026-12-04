using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.SimMed;

/// <summary>
/// UI check (AGENTS §5) of internal injuries (D207) in both themes at the default window size: the scenario editor's injury row, and
/// Treat's bleeding panel with the liver laceration's controls (laparotomy, embolisation).
/// </summary>
public class SimMedInjuryScreenshotTests
{
    /// <summary>Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).</summary>
    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Screenshots_of_internal_injuries(string themeName)
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        var time = new DateTime(2026, 12, 3, 12, 0, 0);
        using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(1));
        vm.Workspace = SimMedWorkspace.Prepare;
        vm.SelectedScenarioItem = vm.ScenarioItems.First(i => ReferenceEquals(i.Scenario, BuiltInScenarios.MotorcycleCrash));
        vm.EditScenarioCommand.Execute(null);

        var window = new Window
        {
            Width = 1536, Height = 864, RequestedThemeVariant = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light,
            Content = new SimMedView { DataContext = vm },
        };
        window.Show();
        void Shot(string name, Func<Control?> into)
        {
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            into()?.BringIntoView();
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            frame!.Save(Path.Combine(folder, $"simmed-injury-{name}-{themeName}.png"), new PngBitmapEncoderOptions());
        }

        // The first phase's "Moves on" label sits just below its bleed and injury rows.
        Shot("editor", () => window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == "Moves on"));

        vm.Physiology.StartScenario(BuiltInScenarios.MotorcycleCrash);
        vm.Workspace = SimMedWorkspace.Treat;
        for (var i = 0; i < 5; i++) vm.Tick();
        Shot("treat", () => window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => Equals(b.Content, "Angioembolisation")));
        window.Close();
    }
}
