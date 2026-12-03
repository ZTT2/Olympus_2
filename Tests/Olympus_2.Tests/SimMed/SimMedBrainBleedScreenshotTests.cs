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

/// <summary>UI check (AGENTS §5) of the scenario editor's Brain bleed section (D193), in both themes at the default window size.</summary>
public class SimMedBrainBleedScreenshotTests
{
    /// <summary>Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).</summary>
    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Screenshots_of_the_brain_bleed_section(string themeName)
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(1));
        vm.Workspace = SimMedWorkspace.Prepare;
        vm.SelectedScenarioItem = vm.ScenarioItems.First(i => ReferenceEquals(i.Scenario, BuiltInScenarios.StrokeOnAnticoagulant));
        vm.EditScenarioCommand.Execute(null);

        var window = new Window
        {
            Width = 1536, Height = 864, RequestedThemeVariant = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light,
            Content = new SimMedView { DataContext = vm },
        };
        window.Show();
        void Shot(string name)
        {
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            // The Phases title just below brings the whole Brain bleed section into view.
            window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Phases").BringIntoView();
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            frame!.Save(Path.Combine(folder, $"simmed-brain-bleed-{name}-{themeName}.png"), new PngBitmapEncoderOptions());
        }

        Shot("auto");
        var editor = vm.Editor!;
        editor.BleedType = editor.BleedTypes.Single(c => c.Value == SimBrainBleedType.Epidural);
        editor.BleedSide = ScenarioEditor.BleedSides.Single(c => c.Value == SimBodySide.Right);
        editor.BleedGcs = 6;
        Shot("chosen");
        window.Close();
    }
}
